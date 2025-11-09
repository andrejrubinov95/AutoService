using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MaterialSkin.Controls;

using AutoService.App.Utils;

namespace AutoService.App.Forms.Inventory
{
    public sealed class StockAdjustmentForm : MaterialForm
    {
        private readonly SessionContext _session;

        private bool CanAdjust => AccessGuard.IsAllowed(_session.Roles, new[] { "role_store", "role_admin" });

        // --- UI ---
        private readonly TableLayoutPanel _root = new() { Dock = DockStyle.Fill, ColumnCount = 1 };
        private readonly Panel _pHeader = new() { Dock = DockStyle.Top, Padding = new Padding(16, 16, 16, 8), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        private readonly Panel _pBody = new() { Dock = DockStyle.Fill, Padding = new Padding(16, 0, 16, 0) };
        private readonly Panel _pFooter = new() { Dock = DockStyle.Bottom, Padding = new Padding(12) };

        private readonly MaterialLabel _lblTitle = new() { Text = "Корректировка склада (ADJ)", AutoSize = true };

        // выбор склада
        private readonly ComboBox _cbWh = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };

        // подбор запчасти
        private readonly TextBox _tbSearch = new() { PlaceholderText = "Поиск (SKU/наименование)…", Width = 280 };
        private readonly Button _btnFind = new() { Text = "Найти", Width = 90 };
        private readonly DataGridView _gridParts = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoGenerateColumns = false
        };
        private readonly BindingSource _bsParts = new();

        // текущий остаток
        private readonly Label _lblCurrent = new() { AutoSize = true, ForeColor = Color.DimGray };

        // ввод корректировки
        private readonly NumericUpDown _numQty = new() { DecimalPlaces = 2, Increment = 1m, Minimum = -100000m, Maximum = 100000m, Width = 120, Value = 0m };
        private readonly NumericUpDown _numPrice = new() { DecimalPlaces = 2, Increment = 1m, Minimum = 0m, Maximum = 1000000m, Width = 120, Value = 0m };
        private readonly TextBox _tbNotes = new() { Width = 460, PlaceholderText = "Заметка (необязательно)" };

        // кнопки
        private readonly MaterialButton _btnPost = new() { Text = "Провести", Width = 140 };
        private readonly MaterialButton _btnClose = new() { Text = "Закрыть", Width = 120 };

        // выбранная строка
        private PartRow? Current => _bsParts.Current as PartRow;

        public StockAdjustmentForm(SessionContext session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));

            Text = "Склад — корректировка (ADJ)";
            MinimumSize = new Size(900, 620);
            StartPosition = FormStartPosition.CenterParent;
            AcceptButton = _btnPost;
            CancelButton = _btnClose;

            ThemeManager.Attach(this);
            BuildUi();
            WireEvents();

            Shown += async (_, __) => await InitAsync();
        }

        private void BuildUi()
        {
            Controls.Add(_root);
            _root.Controls.Add(_pHeader);
            _root.Controls.Add(_pBody);
            _root.Controls.Add(_pFooter);

            // Header
            var head = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true
            };
            head.Controls.Add(_lblTitle);
            _pHeader.Controls.Add(head);

            // --- Body layout ---
            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4
            };
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // фильтры
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // грид заполняет оставшееся
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // текущий остаток
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // ввод
            _pBody.Controls.Add(body);

            // Фильтры (склад + поиск)
            var pFilter = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                Padding = new Padding(0, 8, 0, 6),
                WrapContents = false
            };
            pFilter.Controls.Add(new MaterialLabel { Text = "Склад:", AutoSize = true, Margin = new Padding(0, 10, 8, 0) });
            pFilter.Controls.Add(_cbWh);
            pFilter.Controls.Add(_tbSearch);
            pFilter.Controls.Add(_btnFind);

            // Грид
            _gridParts.DataSource = _bsParts;
            _gridParts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "WarehouseCode", HeaderText = "Склад", Width = 90 });
            _gridParts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "SKU", HeaderText = "SKU", Width = 120 });
            _gridParts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "PartName", HeaderText = "Наименование", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            _gridParts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "QtyOnHand", HeaderText = "На складе", Width = 100, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" } });
            _gridParts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "QtyReserved", HeaderText = "Резерв", Width = 80, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" } });
            _gridParts.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "QtyAvailable", HeaderText = "Доступно", Width = 100, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" } });

            // Текущий остаток
            var pCurrent = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                Padding = new Padding(0, 6, 0, 0)
            };
            pCurrent.Controls.Add(_lblCurrent);

            // Ввод корректировки
            var pInput = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                Padding = new Padding(0, 8, 0, 8),
                WrapContents = false
            };
            pInput.Controls.Add(new MaterialLabel { Text = "Количество (±):", AutoSize = true, Margin = new Padding(0, 10, 8, 0) });
            pInput.Controls.Add(_numQty);
            pInput.Controls.Add(new MaterialLabel { Text = "Цена за ед.:", AutoSize = true, Margin = new Padding(16, 10, 8, 0) });
            pInput.Controls.Add(_numPrice);
            pInput.Controls.Add(_tbNotes);

            body.Controls.Add(pFilter, 0, 0);
            body.Controls.Add(_gridParts, 0, 1);
            body.Controls.Add(pCurrent, 0, 2);
            body.Controls.Add(pInput, 0, 3);

            // --- Footer (надежная верстка кнопок) ---
            var tl = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1
            };
            tl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); // пружина
            tl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));     // Провести
            tl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));     // Закрыть

            _btnPost.Margin = new Padding(0, 0, 8, 0);
            _btnClose.Margin = new Padding(0);

            tl.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 0);
            tl.Controls.Add(_btnPost, 1, 0);
            tl.Controls.Add(_btnClose, 2, 0);

            _pFooter.Controls.Add(tl);
        }

        private void WireEvents()
        {
            _btnClose.Click += (_, __) => Close();
            _btnFind.Click += async (_, __) => await LoadPartsAsync();
            _tbSearch.TextChanged += async (_, __) => await LoadPartsAsync();
            _cbWh.SelectedIndexChanged += async (_, __) => await LoadPartsAsync();

            _gridParts.SelectionChanged += (_, __) => UpdateCurrentInfo();
            _gridParts.CellDoubleClick += async (_, __) => await PostAsync();

            _btnPost.Click += async (_, __) => await PostAsync();
        }

        private async Task InitAsync()
        {
            ApplyRights();
            await LoadWarehousesAsync();
            await LoadPartsAsync();
        }

        private void ApplyRights()
        {
            var can = CanAdjust;
            _cbWh.Enabled = can;
            _tbSearch.Enabled = can;
            _btnFind.Enabled = can;
            _gridParts.Enabled = can;
            _numQty.Enabled = can;
            _numPrice.Enabled = can;
            _tbNotes.Enabled = can;
            _btnPost.Enabled = can;

            if (!can)
                _lblTitle.Text += " — недостаточно прав (требуется role_store / role_admin)";
        }

        // ---------- Data: warehouses ----------
        private async Task LoadWarehousesAsync()
        {
            const string sql = @"SELECT ""WarehouseID"" as WarehouseId, ""Code"" as Code FROM ref.""Warehouse"" ORDER BY ""Code"";";
            var rows = await _session.Sql.QueryAsync<WhRow>(sql);
            var list = rows.ToList();
            if (list.Count == 0) return;

            _cbWh.DataSource = list;
            _cbWh.DisplayMember = "Code";
            _cbWh.ValueMember = "WarehouseId";
        }

        // ---------- Data: parts in warehouse (from rpt view) ----------
        private async Task LoadPartsAsync()
        {
            try
            {
                var wh = _cbWh.SelectedValue as Guid?;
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
                var rows = await _session.Sql.QueryAsync<PartRow>(sql, new { wh, q });
                _bsParts.DataSource = rows.ToList();
                UpdateCurrentInfo();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки позиций:\n" + ex.Message, "Склад", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void UpdateCurrentInfo()
        {
            if (Current == null)
            {
                _lblCurrent.Text = "— позиция не выбрана —";
                return;
            }
            _lblCurrent.Text =
                $"Выбрано: {Current.SKU} — {Current.PartName} | На складе: {Current.QtyOnHand:N2}, " +
                $"Резерв: {Current.QtyReserved:N2}, Доступно: {Current.QtyAvailable:N2}";
        }

        // ---------- Post ADJ ----------
        private async Task PostAsync()
        {
            if (!CanAdjust) return;
            if (_cbWh.SelectedValue is not Guid wh)
            {
                MessageBox.Show("Выберите склад.", "Корректировка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (Current == null)
            {
                MessageBox.Show("Выберите позицию для корректировки.", "Корректировка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var qty = _numQty.Value;
            if (qty == 0)
            {
                MessageBox.Show("Количество не может быть 0.", "Корректировка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var price = _numPrice.Value;

            var confirm = MessageBox.Show(
                $"Провести ADJ для {Current.SKU} ({Current.PartName})\n" +
                $"Склад: {Current.WarehouseCode}\n" +
                $"Кол-во: {qty}  |  Цена: {price:N2}\n\nПродолжить?",
                "Корректировка склада", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

            if (confirm != DialogResult.Yes) return;

            try
            {
                const string ins = @"
INSERT INTO inv.""StockMovement""
(""StockMoveID"", ""WarehouseID"", ""PartID"", ""MoveType"", ""Qty"", ""UnitPrice"",
 ""MoveDateTime"", ""SourceDocType"", ""SourceDocID"", ""Notes"")
VALUES (gen_random_uuid(), @Wh, @Part, 'ADJ', @Qty, @Price,
        now(), 'ManualADJ', NULL, @Notes);";
                await _session.Sql.ExecuteAsync(ins, new
                {
                    Wh = wh,
                    Part = Current.PartId,
                    Qty = qty,
                    Price = price,
                    Notes = _tbNotes.Text
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка проведения корректировки:\n" + ex.Message, "Склад", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------- DTOs ----------
        private sealed class WhRow
        {
            public Guid WarehouseId { get; set; }
            public string Code { get; set; } = "";
        }

        private sealed class PartRow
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
    }
}
