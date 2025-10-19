using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using AutoService.Data;

namespace AutoService.App.Forms.Dashboard
{
    public sealed class DashboardControl : UserControl
    {
        private readonly SessionContext _session;

        // ---- UI ----
        private readonly Panel _top = new() { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8) };
        private readonly DateTimePicker _dtFrom = new() { Width = 120, Format = DateTimePickerFormat.Short };
        private readonly DateTimePicker _dtTo = new() { Width = 120, Format = DateTimePickerFormat.Short };
        private readonly Button _btnRefresh = new() { Text = "Обновить", Width = 100, Margin = new Padding(8, 8, 0, 8) };

        private readonly TableLayoutPanel _grid = new()
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            ColumnCount = 2,
            AutoSize = true,
            AutoScroll = true
        };

        // «Карточки»
        private readonly Label _woLbl = MakeCard("Наряды за период", 340);
        private readonly Label _invLbl = MakeCard("Склад (сейчас)", 340);
        private readonly Label _arLbl = MakeCard("Продажи / AR", 340);

        private readonly DataGridView _recent = new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AutoGenerateColumns = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            Height = 220
        };

        public DashboardControl(SessionContext session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            Dock = DockStyle.Fill;

            BuildUi();
            WireEvents();

            _dtFrom.Value = DateTime.Today.AddDays(-30);
            _dtTo.Value = DateTime.Today;

            _ = LoadDataAsync();
        }

        private void BuildUi()
        {
            SuspendLayout();

            // --- Top bar ------------------------------------------------------------
            _top.Controls.Clear();
            _top.Dock = DockStyle.Top;
            _top.Height = 48;
            _top.Padding = new Padding(8);

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                RowCount = 1,
                ColumnCount = 5,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // "Дата с:"
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // _dtFrom
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // "по:"
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // _dtTo
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // _btnRefresh

            var lbFrom = new Label { Text = "Дата с:", AutoSize = true, Margin = new Padding(0, 12, 6, 0) };
            var lbTo = new Label { Text = "по:", AutoSize = true, Margin = new Padding(12, 12, 6, 0) };

            _dtFrom.Margin = new Padding(0, 8, 0, 8);
            _dtTo.Margin = new Padding(0, 8, 0, 8);
            _btnRefresh.Margin = new Padding(8, 8, 0, 8);
            _btnRefresh.AutoSize = true;

            header.Controls.Add(lbFrom, 0, 0);
            header.Controls.Add(_dtFrom, 1, 0);
            header.Controls.Add(lbTo, 2, 0);
            header.Controls.Add(_dtTo, 3, 0);
            header.Controls.Add(_btnRefresh, 4, 0);

            _top.Controls.Add(header);

            // --- Grid area ----------------------------------------------------------
            _grid.Margin = new Padding(0);
            _grid.Padding = new Padding(12);

            // Важно: сначала Fill, затем Top (фон → передний план)
            Controls.Clear();
            Controls.Add(_grid);
            Controls.Add(_top);

            // Конфигурация таблицы карточек
            _grid.Controls.Clear();
            _grid.ColumnStyles.Clear();
            _grid.RowStyles.Clear();

            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _grid.Controls.Add(_woLbl, 0, 0);
            _grid.Controls.Add(_invLbl, 1, 0);
            _grid.Controls.Add(_arLbl, 0, 1);

            var lastPanel = new Panel { Dock = DockStyle.Fill };
            lastPanel.Controls.Add(_recent);
            lastPanel.Controls.Add(new Label { Text = "Последние наряды/счета", Dock = DockStyle.Top, Height = 24 });
            _grid.Controls.Add(lastPanel, 0, 2);
            _grid.SetColumnSpan(lastPanel, 2);

            // Колонки грида — добавим один раз
            if (_recent.Columns.Count == 0)
            {
                _recent.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Kind", HeaderText = "Тип", Width = 90 });
                _recent.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Number", HeaderText = "Номер", Width = 120 });
                _recent.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Date", HeaderText = "Дата", Width = 110, DefaultCellStyle = new DataGridViewCellStyle { Format = "d" } });
                _recent.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Статус", Width = 120 });
                _recent.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Customer", HeaderText = "Клиент", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
                _recent.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Total", HeaderText = "Сумма", Width = 100, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" } });
            }

            ResumeLayout();
        }

        private static Label MakeCard(string title, int width) => new()
        {
            Text = title + "\n—",
            AutoSize = false,
            Width = width,
            Height = 140,
            Margin = new Padding(8),
            BorderStyle = BorderStyle.FixedSingle,
            Padding = new Padding(12),
            Font = new Font(SystemFonts.MessageBoxFont, FontStyle.Regular)
        };

        private void WireEvents() => _btnRefresh.Click += async (_, __) => await LoadDataAsync();

        // ---------------- Load ----------------
        private async Task LoadDataAsync()
        {
            try
            {
                var d1 = _dtFrom.Value.Date;
                var d2 = _dtTo.Value.Date;

                // 1) Наряды по статусам + суммы
                var woSql = @"
WITH l AS (SELECT woid, SUM(linetotal) labor FROM doc.wolabor GROUP BY woid),
     p AS (SELECT woid, SUM(linetotal) parts FROM doc.wopart  GROUP BY woid)
SELECT w.status                AS Status,
       COUNT(*)                AS Cnt,
       COALESCE(SUM(l.labor),0) AS LaborTotal,
       COALESCE(SUM(p.parts),0) AS PartsTotal,
       COALESCE(SUM(COALESCE(l.labor,0)+COALESCE(p.parts,0)),0) AS GrandTotal
FROM doc.workorder w
LEFT JOIN l ON l.woid=w.woid
LEFT JOIN p ON p.woid=w.woid
WHERE w.wodate BETWEEN @d1 AND @d2
GROUP BY w.status
ORDER BY w.status;";

                var woRows = await _session.Sql.QueryAsync<WoSummaryRow>(woSql, new { d1, d2 });

                string woText = "Наряды за период\n" +
                                (woRows.Any()
                                    ? string.Join("\n", woRows.Select(r =>
                                        $"{r.Status,-10}  {r.Cnt,3} шт  | {r.GrandTotal,10:N2}"))
                                    : "—");
                _woLbl.Text = woText;

                // 2) Склад: общие итоги и количество алертов
                var invSql = @"
SELECT
  COUNT(*)                         AS Positions,
  COALESCE(SUM(""QtyOnHand""),0)   AS QtyOnHand,
  COALESCE(SUM(""QtyReserved""),0) AS QtyReserved,
  COALESCE(SUM(""QtyOnHand""-""QtyReserved""),0) AS QtyAvailable
FROM rpt.""vw_InventoryOnDate"";";
                var inv = await _session.Sql.QuerySingleAsync<InvSummary>(invSql);

                var alerts = await _session.Sql.QuerySingleAsync<int>(
                    @"SELECT COUNT(*) FROM rpt.""vw_MinStockAlerts"";");

                _invLbl.Text = $"Склад (сейчас)\n" +
                               $"Позиций: {inv.Positions}\n" +
                               $"На складе: {inv.QtyOnHand:N2}\n" +
                               $"Резерв:   {inv.QtyReserved:N2}\n" +
                               $"Доступно: {inv.QtyAvailable:N2}\n" +
                               $"Мин.запасы: {alerts}";

                // 3) AR: счета, платежи (всегда одна строка из-за COALESCE)
                var arInv = await _session.Sql.QuerySingleAsync<decimal>(
                    @"SELECT COALESCE(SUM(totalamount),0) FROM doc.customerinvoice
                      WHERE invdate BETWEEN @d1 AND @d2;", new { d1, d2 });

                var arOpen = await _session.Sql.QuerySingleAsync<decimal>(
                    @"SELECT COALESCE(SUM(totalamount),0) FROM doc.customerinvoice
                      WHERE status='Open' AND invdate BETWEEN @d1 AND @d2;", new { d1, d2 });

                var arPay = await _session.Sql.QuerySingleAsync<decimal>(
                    @"SELECT COALESCE(SUM(amount),0) FROM doc.customerpayment
                      WHERE paydate BETWEEN @d1 AND @d2;", new { d1, d2 });

                _arLbl.Text = $"Продажи / AR\n" +
                              $"Счета:   {arInv:N2}\n" +
                              $"Открыто: {arOpen:N2}\n" +
                              $"Платежи: {arPay:N2}\n" +
                              $"Баланс:  {(arInv - arPay):N2}";

                // 4) Последние документы (5 нарядов + 5 счетов)
                var lastSql = @"
WITH l AS (SELECT woid, SUM(linetotal) labor FROM doc.wolabor GROUP BY woid),
     p AS (SELECT woid, SUM(linetotal) parts FROM doc.wopart  GROUP BY woid),
     last_wo AS (
       SELECT 'WO'::text AS kind, wonumber AS number, wodate AS dt, status,
              c.name AS customer, COALESCE(l.labor,0)+COALESCE(p.parts,0) AS total
       FROM doc.workorder w
       LEFT JOIN l ON l.woid=w.woid
       LEFT JOIN p ON p.woid=w.woid
       LEFT JOIN ref.customer c ON c.customerid=w.customerid
       ORDER BY wodate DESC
       LIMIT 5
     ),
     last_inv AS (
       SELECT 'INV'::text AS kind, invnumber AS number, invdate AS dt, status,
              c.name AS customer, totalamount AS total
       FROM doc.customerinvoice i
       LEFT JOIN ref.customer c ON c.customerid=i.customerid
       ORDER BY invdate DESC
       LIMIT 5
     )
SELECT kind, number, dt AS ""Date"", status, customer, total FROM last_wo
UNION ALL
SELECT kind, number, dt AS ""Date"", status, customer, total FROM last_inv
ORDER BY ""Date"" DESC;";
                var last = await _session.Sql.QueryAsync<RecentRow>(lastSql);
                _recent.DataSource = last.ToList();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки Dashboard:\n" + ex.Message,
                    "Dashboard", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---- DTOs ----
        private sealed class WoSummaryRow
        {
            public string Status { get; set; } = "";
            public int Cnt { get; set; }
            public decimal LaborTotal { get; set; }
            public decimal PartsTotal { get; set; }
            public decimal GrandTotal { get; set; }
        }
        private sealed class InvSummary
        {
            public int Positions { get; set; }
            public decimal QtyOnHand { get; set; }
            public decimal QtyReserved { get; set; }
            public decimal QtyAvailable { get; set; }
        }
        private sealed class RecentRow
        {
            public string Kind { get; set; } = "";
            public string Number { get; set; } = "";
            public DateTime Date { get; set; }
            public string Status { get; set; } = "";
            public string Customer { get; set; } = "";
            public decimal Total { get; set; }
        }
    }
}
