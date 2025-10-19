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
    public sealed class SupplierInvoiceForm : MaterialForm
    {
        private readonly SessionContext _session;
        private readonly bool _canEdit;
        private readonly Guid _poId;

        // ------ UI ------
        private readonly TableLayoutPanel _root = new() { Dock = DockStyle.Fill, ColumnCount = 1 };

        // Header
        private readonly Panel _pHeader = new() { Dock = DockStyle.Top, Height = 110, Padding = new Padding(16) };
        private readonly MaterialLabel _lblTitle = new() { Text = "Поступление по заказу", AutoSize = true };
        private readonly Label _lblPoInfo = new() { AutoSize = true, ForeColor = Color.DimGray };

        private readonly DateTimePicker _dtInvDate = new() { Format = DateTimePickerFormat.Short, Width = 120 };
        private readonly TextBox _tbInvNumber = new() { Width = 180, PlaceholderText = "Номер счёта (опц.)" };
        private readonly ComboBox _cbWhDefault = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };

        // Grid
        private readonly Panel _pGrid = new() { Dock = DockStyle.Fill, Padding = new Padding(16, 0, 16, 8) };
        private readonly DataGridView _grid = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = false,
            AllowUserToAddRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoGenerateColumns = false
        };
        private readonly BindingSource _bs = new();

        // Footer
        private readonly Panel _pFooter = new() { Dock = DockStyle.Bottom, Height = 60, Padding = new Padding(12) };
        private readonly MaterialButton _btnPost = new() { Text = "Провести поступление", Width = 210 };
        private readonly MaterialButton _btnClose = new() { Text = "Закрыть", Width = 120 };

        public SupplierInvoiceForm(SessionContext session, Guid poId)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _poId = poId;
            _canEdit = AccessGuard.IsAllowed(_session.Roles, new[] { "role_ap", "role_admin" });

            Text = "Поступление (Supplier Invoice)";
            MinimumSize = new Size(1000, 650);
            StartPosition = FormStartPosition.CenterParent;

            ThemeManager.Attach(this);
            BuildUi();
            WireEvents();

            Shown += async (_, __) => await InitAsync();
        }

        // ---------- UI ----------
        private void BuildUi()
        {
            Controls.Add(_root);
            _root.Controls.Add(_pHeader);
            _root.Controls.Add(_pGrid);
            _root.Controls.Add(_pFooter);

            // Header content
            var hdr = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, AutoSize = true };
            hdr.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            hdr.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            hdr.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            hdr.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            var row1 = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 28, Padding = new Padding(0, 0, 0, 6) };
            row1.Controls.Add(_lblTitle);

            var row2 = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 28, Padding = new Padding(0, 0, 0, 6) };
            row2.Controls.Add(_lblPoInfo);

            var row3 = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(0, 6, 0, 0) };
            row3.Controls.Add(new MaterialLabel { Text = "Дата счёта:", AutoSize = true, Margin = new Padding(0, 6, 8, 0) });
            row3.Controls.Add(_dtInvDate);
            row3.Controls.Add(new MaterialLabel { Text = "№ счёта:", AutoSize = true, Margin = new Padding(16, 6, 8, 0) });
            row3.Controls.Add(_tbInvNumber);
            row3.Controls.Add(new MaterialLabel { Text = "Склад по умолчанию:", AutoSize = true, Margin = new Padding(16, 6, 8, 0) });
            row3.Controls.Add(_cbWhDefault);

            var box = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            box.Controls.Add(row1);
            box.Controls.Add(row2);
            box.Controls.Add(row3);
            _pHeader.Controls.Add(box);

            // Grid
            _grid.DataSource = _bs;
            // Columns
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "LineNo", HeaderText = "#", Width = 40, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "SKU", HeaderText = "SKU", Width = 120, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "PartName", HeaderText = "Номенклатура", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "QtyOrdered", HeaderText = "Заказано", Width = 90, ReadOnly = true, DefaultCellStyle = NumRight() });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "QtyReceived", HeaderText = "Уже получено", Width = 110, ReadOnly = true, DefaultCellStyle = NumRight() });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "QtyRemaining", HeaderText = "Остаток к получ.", Width = 120, ReadOnly = true, DefaultCellStyle = NumRight() });

            var colRec = new DataGridViewTextBoxColumn { DataPropertyName = "QtyToReceive", HeaderText = "К получению", Width = 110, DefaultCellStyle = NumRight() };
            _grid.Columns.Add(colRec);
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "UnitPrice", HeaderText = "Цена", Width = 100, ReadOnly = true, DefaultCellStyle = NumRight() });

            // Склад на строку
            var colWh = new DataGridViewComboBoxColumn
            {
                DataPropertyName = "WarehouseId",
                HeaderText = "Склад",
                Width = 160,
                DisplayMember = "Code",
                ValueMember = "WarehouseId",
                FlatStyle = FlatStyle.Flat
            };
            _grid.Columns.Add(colWh);

            _pGrid.Controls.Add(_grid);

            // Footer
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, Width = 360 };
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
            _grid.ReadOnly = !_canEdit; // разрешаем править только QtyToReceive и WarehouseId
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

            _cbWhDefault.SelectedIndexChanged += (_, __) =>
            {
                // при выборе "склада по умолчанию" — проставим в пустых строках
                if (_bs.List is not System.Collections.IEnumerable list) return;
                foreach (var obj in list)
                {
                    if (obj is Row r && r.WarehouseId == Guid.Empty && _cbWhDefault.SelectedValue is Guid wh)
                        r.WarehouseId = wh;
                }
                _grid.Refresh();
            };
        }

        // ---------- Init/Data ----------
        private async Task InitAsync()
        {
            _dtInvDate.Value = DateTime.Today;
            await LoadWarehousesAsync();
            await LoadPoAsync();
            await LoadItemsAsync();
        }

        private async Task LoadWarehousesAsync()
        {
            const string sql = @"SELECT ""WarehouseID"" as WarehouseId, ""Code"" as Code FROM ref.""Warehouse"" ORDER BY ""Code"";";
            var wh = (await _session.Sql.QueryAsync<WhRow>(sql)).ToList();

            _cbWhDefault.DataSource = wh.ToList();
            _cbWhDefault.DisplayMember = "Code";
            _cbWhDefault.ValueMember = "WarehouseId";

            // Привяжем к колонке склада источник данных
            if (_grid.Columns.OfType<DataGridViewComboBoxColumn>().FirstOrDefault(c => c.HeaderText == "Склад") is { } colWh)
            {
                colWh.DataSource = wh;
            }
        }

        private async Task LoadPoAsync()
        {
            const string sql = @"
SELECT p.""PONumber"", p.""PODate"", p.""Status"", s.""Name"" as SupplierName
FROM doc.""PurchaseOrder"" p
JOIN ref.""Supplier"" s ON s.""SupplierID"" = p.""SupplierID""
WHERE p.""POID""=@id;";
            var row = await _session.Sql.QuerySingleAsync<PoInfo>(sql, new { id = _poId });
            _lblPoInfo.Text = $"{row.PONumber} от {row.PODate:d} | Поставщик: {row.SupplierName} | Статус: {row.Status}";
        }

        private async Task LoadItemsAsync()
        {
            // уже полученное считаем по движениям IN, привязавшимся к POItem
            const string sql = @"
WITH items AS (
  SELECT i.""POItemID"", i.""POID"", i.""LineNo"", i.""PartID"",
         p.""SKU"", p.""PartName"",
         i.""QtyOrdered"", i.""UnitPrice""
  FROM doc.""POItem"" i
  JOIN ref.""Part"" p ON p.""PartID"" = i.""PartID""
  WHERE i.""POID""=@id
),
recv AS (
  SELECT sm.""SourceDocID"" as ""POItemID"",
         SUM(CASE WHEN sm.""MoveType""='IN' THEN sm.""Qty"" ELSE 0 END)::numeric(18,2) as ""QtyReceived""
  FROM inv.""StockMovement"" sm
  WHERE sm.""SourceDocType""='POItem'
  GROUP BY sm.""SourceDocID""
)
SELECT
  it.""POItemID"" as ""POItemId"",
  it.""LineNo""   as ""LineNo"",
  it.""PartID""   as ""PartId"",
  it.""SKU""      as ""SKU"",
  it.""PartName"" as ""PartName"",
  it.""QtyOrdered""::numeric(18,2) as ""QtyOrdered"",
  COALESCE(r.""QtyReceived"",0)::numeric(18,2) as ""QtyReceived"",
  (it.""QtyOrdered"" - COALESCE(r.""QtyReceived"",0))::numeric(18,2) as ""QtyRemaining"",
  it.""UnitPrice""::numeric(18,2) as ""UnitPrice""
FROM items it
LEFT JOIN recv r ON r.""POItemID"" = it.""POItemID""
ORDER BY it.""LineNo"";";
            var rows = (await _session.Sql.QueryAsync<Row>(sql, new { id = _poId })).ToList();

            // выставим по умолчанию «к получению» = остаток, и склад — выбранный общий
            Guid defaultWh = _cbWhDefault.SelectedValue is Guid g ? g : Guid.Empty;
            foreach (var r in rows)
            {
                r.QtyToReceive = Math.Max(0, r.QtyRemaining);
                r.WarehouseId = defaultWh;
            }

            _bs.DataSource = rows;
            _grid.Refresh();
        }

        // ---------- Post (Create SupplierInvoice + IN movements) ----------
        private async Task PostAsync()
        {
            if (!_canEdit) return;

            var lines = _bs.List.Cast<object>().OfType<Row>().ToList();
            if (lines.Count == 0) return;

            // Валидация
            foreach (var r in lines)
            {
                if (r.QtyToReceive < 0) { MessageBox.Show("Количество к получению не может быть отрицательным.", "Поступление", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                if (r.QtyToReceive > r.QtyRemaining + 0.0001m)
                {
                    MessageBox.Show($"Строка #{r.LineNo}: к получению больше остатка.", "Поступление", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (r.QtyToReceive > 0 && r.WarehouseId == Guid.Empty)
                {
                    MessageBox.Show($"Строка #{r.LineNo}: не выбран склад.", "Поступление", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }

            var toPost = lines.Where(x => x.QtyToReceive > 0).ToList();
            if (toPost.Count == 0)
            {
                MessageBox.Show("Нечего проводить — введите количества к получению.", "Поступление", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (MessageBox.Show("Провести поступление и создать складские движения?", "Поступление",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            try
            {
                // создаём счет поставщика
                var invDate = _dtInvDate.Value.Date;
                var invNo = string.IsNullOrWhiteSpace(_tbInvNumber.Text) ? null : _tbInvNumber.Text.Trim();
                decimal total = toPost.Sum(x => x.QtyToReceive * x.UnitPrice);

                const string insInv = @"
INSERT INTO doc.""SupplierInvoice""
(""SupplierInvoiceID"", ""POID"", ""InvoiceNumber"", ""InvoiceDate"", ""TotalAmount"")
VALUES (gen_random_uuid(), @po, @no, @dt, @tot)
RETURNING ""SupplierInvoiceID"";";
                var invId = await _session.Sql.QuerySingleAsync<Guid>(insInv, new { po = _poId, no = invNo, dt = invDate, tot = total });

                // движения прихода по строкам
                const string insMove = @"
INSERT INTO inv.""StockMovement""
(""StockMoveID"", ""WarehouseID"", ""PartID"", ""MoveType"", ""Qty"", ""UnitPrice"", ""SourceDocType"", ""SourceDocID"", ""MoveDate"")
VALUES (gen_random_uuid(), @wh, @part, 'IN', @qty, @price, 'POItem', @poItem, now());";

                foreach (var r in toPost)
                {
                    await _session.Sql.ExecuteAsync(insMove, new
                    {
                        wh = r.WarehouseId,
                        part = r.PartId,
                        qty = r.QtyToReceive,
                        price = r.UnitPrice,
                        poItem = r.POItemId
                    });
                }

                // Проверим: все ли получено — если да, отметим заказ как Received
                const string chkSql = @"
WITH ord AS (
  SELECT SUM(i.""QtyOrdered"") as q FROM doc.""POItem"" i WHERE i.""POID""=@id
),
rcv AS (
  SELECT SUM(CASE WHEN sm.""MoveType""='IN' THEN sm.""Qty"" ELSE 0 END) as q
  FROM inv.""StockMovement"" sm
  JOIN doc.""POItem"" i ON i.""POItemID"" = sm.""SourceDocID""
  WHERE sm.""SourceDocType""='POItem' AND i.""POID""=@id
)
SELECT COALESCE((SELECT q FROM ord),0) <= COALESCE((SELECT q FROM rcv),0) as all_received;";
                bool allReceived = await _session.Sql.QuerySingleAsync<bool>(chkSql, new { id = _poId });

                if (allReceived)
                {
                    const string upd = @"UPDATE doc.""PurchaseOrder"" SET ""Status""='Received' WHERE ""POID""=@id;";
                    await _session.Sql.ExecuteAsync(upd, new { id = _poId });
                }
                else
                {
                    const string upd = @"UPDATE doc.""PurchaseOrder"" SET ""Status""='Ordered' WHERE ""POID""=@id AND ""Status""='Draft';";
                    await _session.Sql.ExecuteAsync(upd, new { id = _poId });
                }

                MessageBox.Show($"Поступление проведено.\nСчёт: {invNo ?? "(без номера)"} от {invDate:d}\nСумма: {total:N2}",
                    "Поступление", MessageBoxButtons.OK, MessageBoxIcon.Information);

                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка проведения поступления:\n" + ex.Message, "Поступление", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------- DTOs ----------
        private sealed class WhRow
        {
            public Guid WarehouseId { get; set; }
            public string Code { get; set; } = "";
        }

        private sealed class PoInfo
        {
            public string PONumber { get; set; } = "";
            public DateTime PODate { get; set; }
            public string Status { get; set; } = "";
            public string SupplierName { get; set; } = "";
        }

        private sealed class Row
        {
            public Guid POItemId { get; set; }
            public int LineNo { get; set; }
            public Guid PartId { get; set; }
            public string SKU { get; set; } = "";
            public string PartName { get; set; } = "";
            public decimal QtyOrdered { get; set; }
            public decimal QtyReceived { get; set; }
            public decimal QtyRemaining { get; set; }
            public decimal QtyToReceive { get; set; }
            public decimal UnitPrice { get; set; }
            public Guid WarehouseId { get; set; } // для ComboBox
        }
    }
}

