using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AutoService.Data;
using AutoService.App.Utils;              // CsvExporter
using AutoService.App.Controls;          // PrimaryButton (если есть)

namespace AutoService.App.Forms.WorkOrders
{
    public sealed class WoListControl : UserControl
    {
        private readonly SessionContext _session;

        // ---- UI ----
        private readonly Panel _top = new() { Dock = DockStyle.Top, Height = 64 };
        private readonly Label _lblFrom = new() { Text = "Дата с:", AutoSize = true, Margin = new Padding(8, 12, 8, 8) };
        private readonly DateTimePicker _dtFrom = new() { Format = DateTimePickerFormat.Short, Width = 120, Margin = new Padding(0, 8, 8, 8) };
        private readonly Label _lblTo = new() { Text = "по:", AutoSize = true, Margin = new Padding(8, 12, 8, 8) };
        private readonly DateTimePicker _dtTo = new() { Format = DateTimePickerFormat.Short, Width = 120, Margin = new Padding(0, 8, 8, 8) };
        private readonly Label _lblStatus = new() { Text = "Статус:", AutoSize = true, Margin = new Padding(16, 12, 8, 8) };
        private readonly ComboBox _cbStatus = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150, Margin = new Padding(0, 8, 8, 8) };
        private readonly Button _btnRefresh = new PrimaryButton { Text = "Обновить", Width = 110, Margin = new Padding(12, 8, 8, 8) };
        private readonly Button _btnExport = new PrimaryButton { Text = "Экспорт CSV", Width = 120, Margin = new Padding(4, 8, 8, 8) };
        private readonly Button _btnToday = new PrimaryButton { Text = "Сегодня", Width = 90, Margin = new Padding(4, 8, 8, 8) };
        private readonly Button _btnNew = new PrimaryButton { Text = "Создать", Width = 100, Margin = new Padding(12, 8, 8, 8) };
        private readonly Button _btnOpen = new PrimaryButton { Text = "Открыть", Width = 100, Margin = new Padding(4, 8, 8, 8) };


        private readonly DataGridView _grid = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoGenerateColumns = false
        };

        private readonly BindingSource _bs = new();
        private CancellationTokenSource? _loadCts;

        // ---- Модель строки списка ----
        public sealed class WoRow
        {
            public Guid WOID { get; set; }
            public string WONumber { get; set; } = "";
            public DateTime WODate { get; set; }
            public string Status { get; set; } = "";
            public string CustomerName { get; set; } = "";
            public string VIN { get; set; } = "";
            public string PlateNumber { get; set; } = "";
            public decimal LaborTotal { get; set; }
            public decimal PartTotal { get; set; }
            public decimal Total => LaborTotal + PartTotal;
        }

        // ---- Событие выбора ----
        public event EventHandler<Guid>? WorkOrderChosen;

        public WoListControl(SessionContext session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            Dock = DockStyle.Fill;

            BuildTopPanel();
            BuildGrid();

            Controls.Add(_grid);
            Controls.Add(_top);

            // Значения по умолчанию: сегодня
            var now = DateTime.Now.Date;
            _dtFrom.Value = now;
            _dtTo.Value = now;

            // события
            _btnRefresh.Click += async (_, __) => await LoadDataAsync();
            _btnExport.Click += (_, __) => CsvExporter.Export(_grid, "workorders.csv", FindForm());
            _btnToday.Click += (_, __) =>
            {
                var d = DateTime.Now.Date;
                _dtFrom.Value = d;
                _dtTo.Value = d;
                _ = LoadDataAsync();
            };

            _cbStatus.SelectedIndexChanged += async (_, __) => await LoadDataAsync();
            _dtFrom.ValueChanged += async (_, __) => await LoadDataAsync();
            _dtTo.ValueChanged += async (_, __) => await LoadDataAsync();

            _grid.CellDoubleClick += (_, __) => RaiseChosen();
            _grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.Handled = true; RaiseChosen(); } };
            _btnNew.Click += (_, __) => OpenNew();
            _btnOpen.Click += (_, __) => OpenSelected();

            this.KeyDown += (_, e) =>
            {
                if (e.Control && e.KeyCode == Keys.N) { OpenNew(); e.Handled = true; }
                if (e.KeyCode == Keys.Enter) { OpenSelected(); e.Handled = true; }
            };


            // стартовая загрузка
            _ = LoadDataAsync();
        }

        private void BuildTopPanel()
        {
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(8),
                AutoSize = false
            };

            _cbStatus.Items.AddRange(new object[] { "Все", "Draft", "InProgress", "Done", "Closed" });
            _cbStatus.SelectedIndex = 0;

            flow.Controls.Add(_lblFrom);
            flow.Controls.Add(_dtFrom);
            flow.Controls.Add(_lblTo);
            flow.Controls.Add(_dtTo);
            flow.Controls.Add(_lblStatus);
            flow.Controls.Add(_cbStatus);
            flow.Controls.Add(_btnRefresh);
            flow.Controls.Add(_btnExport);
            flow.Controls.Add(_btnToday);
            flow.Controls.Add(_btnNew);
            flow.Controls.Add(_btnOpen);

            _top.Controls.Add(flow);
        }

        private void BuildGrid()
        {
            _grid.DataSource = _bs;

            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(WoRow.WONumber),
                HeaderText = "Наряд",
                Width = 120
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(WoRow.WODate),
                HeaderText = "Дата",
                Width = 100,
                DefaultCellStyle = new DataGridViewCellStyle { Format = "d" }
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(WoRow.Status),
                HeaderText = "Статус",
                Width = 110
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(WoRow.CustomerName),
                HeaderText = "Клиент",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(WoRow.VIN),
                HeaderText = "VIN",
                Width = 140
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(WoRow.PlateNumber),
                HeaderText = "Госномер",
                Width = 100
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(WoRow.LaborTotal),
                HeaderText = "Работы",
                Width = 90,
                DefaultCellStyle = new DataGridViewCellStyle { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight }
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(WoRow.PartTotal),
                HeaderText = "Запчасти",
                Width = 90,
                DefaultCellStyle = new DataGridViewCellStyle { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight }
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(WoRow.Total),
                HeaderText = "Итого",
                Width = 100,
                DefaultCellStyle = new DataGridViewCellStyle { Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight }
            });
        }

        private void RaiseChosen()
        {
            if (_bs.Current is WoRow row)
                WorkOrderChosen?.Invoke(this, row.WOID);
        }

        // ------------------ Загрузка данных ------------------

        public async Task LoadDataAsync()
        {
            _loadCts?.Cancel();
            _loadCts = new CancellationTokenSource();
            var ct = _loadCts.Token;

            try
            {
                var dateFrom = _dtFrom.Value.Date;
                var dateTo = _dtTo.Value.Date;
                if (dateTo < dateFrom) dateTo = dateFrom;

                string? status = _cbStatus.SelectedIndex <= 0 ? null : _cbStatus.SelectedItem?.ToString();

                const string sql = @"
SELECT
  w.""WOID"",
  w.""WONumber"",
  w.""WODate"",
  w.""Status"",
  c.""Name""       AS ""CustomerName"",
  v.""VIN"",
  v.""PlateNumber"",
  COALESCE((SELECT sum(l.""LineTotal"") FROM doc.""WOLabor"" l WHERE l.""WOID""=w.""WOID""),0) AS ""LaborTotal"",
  COALESCE((SELECT sum(p.""LineTotal"") FROM doc.""WOPart""  p WHERE p.""WOID""=w.""WOID""),0) AS ""PartTotal""
FROM doc.""WorkOrder"" w
JOIN ref.""Customer"" c ON c.""CustomerID"" = w.""CustomerID""
JOIN ref.""Vehicle""  v ON v.""VehicleID""  = w.""VehicleID""
WHERE w.""WODate"" >= @d1 AND w.""WODate"" <= @d2
  AND (@st IS NULL OR w.""Status"" = @st)
ORDER BY w.""WODate"" DESC, w.""WONumber"" DESC;";

                var rows = await _session.Sql.QueryAsync<WoRow>(sql, new { d1 = dateFrom, d2 = dateTo, st = status }, ct: ct);
                _bs.DataSource = rows.ToList();
            }
            catch (OperationCanceledException) { /* ignore */ }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка загрузки списка нарядов:\n{ex.Message}", "AutoService",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async void OpenNew()
        {
            using var dlg = new AutoService.App.Forms.WorkOrders.WoEditorForm(_session);
            dlg.ShowDialog(FindForm());
            await LoadDataAsync();
        }

        private async void OpenSelected()
        {
            if (_bs.Current is not WoRow row) return;
            using var dlg = new AutoService.App.Forms.WorkOrders.WoEditorForm(_session, row.WOID);
            dlg.ShowDialog(FindForm());
            await LoadDataAsync();
        }

    }
}
