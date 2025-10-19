using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MaterialSkin.Controls;
using AutoService.App.Utils;       // CsvExporter

namespace AutoService.App.Forms.Reports
{
    /// <summary>
    /// Хост отчётов (только чтение): каждая вкладка показывает представление из схемы rpt
    /// и умеет экспортировать текущую таблицу в CSV.
    /// </summary>
    public sealed class ReportHostForm : MaterialForm
    {
        private readonly SessionContext _session;

        // ---- UI ----
        private readonly MaterialTabControl _tabs = new() { Dock = DockStyle.Fill };
        private readonly TabPage _tabSales = new() { Text = "Выручка" };
        private readonly TabPage _tabPurch = new() { Text = "Закупки" };
        private readonly TabPage _tabAR = new() { Text = "Дебиторка" };
        private readonly TabPage _tabAP = new() { Text = "Кредиторка" };
        private readonly TabPage _tabWO = new() { Text = "Наряды" };

        // Композитные блоки «панель инструментов + грид»
        private GridBlock _sales = null!;
        private GridBlock _purch = null!;
        private GridBlock _ar = null!;
        private GridBlock _ap = null!;
        private GridBlock _wo = null!;

        public ReportHostForm(SessionContext session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));

            Text = "Отчёты";
            MinimumSize = new Size(1100, 700);
            StartPosition = FormStartPosition.CenterParent;

            ThemeManager.Attach(this);
            BuildUi();
            WireEvents();

            Shown += async (_, __) => await InitAsync();
        }

        private void BuildUi()
        {
            Controls.Add(_tabs);
            _tabs.TabPages.AddRange(new[] { _tabSales, _tabPurch, _tabAR, _tabAP, _tabWO });

            _sales = new GridBlock("Обновить", "Экспорт CSV");
            _purch = new GridBlock("Обновить", "Экспорт CSV");
            _ar = new GridBlock("Обновить", "Экспорт CSV");
            _ap = new GridBlock("Обновить", "Экспорт CSV");
            _wo = new GridBlock("Обновить", "Экспорт CSV");

            _tabSales.Controls.Add(_sales.Host);
            _tabPurch.Controls.Add(_purch.Host);
            _tabAR.Controls.Add(_ar.Host);
            _tabAP.Controls.Add(_ap.Host);
            _tabWO.Controls.Add(_wo.Host);
        }

        private void WireEvents()
        {
            _sales.BtnRefresh.Click += async (_, __) => await LoadSalesAsync();
            _purch.BtnRefresh.Click += async (_, __) => await LoadPurchAsync();
            _ar.BtnRefresh.Click += async (_, __) => await LoadARAsync();
            _ap.BtnRefresh.Click += async (_, __) => await LoadAPAsync();
            _wo.BtnRefresh.Click += async (_, __) => await LoadWOAsync();

            _sales.BtnExport.Click += (_, __) => CsvExporter.Export(_sales.Grid, "sales.csv", this);
            _purch.BtnExport.Click += (_, __) => CsvExporter.Export(_purch.Grid, "purchases.csv", this);
            _ar.BtnExport.Click += (_, __) => CsvExporter.Export(_ar.Grid, "ar_aging.csv", this);
            _ap.BtnExport.Click += (_, __) => CsvExporter.Export(_ap.Grid, "ap_aging.csv", this);
            _wo.BtnExport.Click += (_, __) => CsvExporter.Export(_wo.Grid, "workorders.csv", this);

            _tabs.SelectedIndexChanged += async (_, __) =>
            {
                if (_tabs.SelectedTab == _tabSales) await LoadSalesAsync();
                else if (_tabs.SelectedTab == _tabPurch) await LoadPurchAsync();
                else if (_tabs.SelectedTab == _tabAR) await LoadARAsync();
                else if (_tabs.SelectedTab == _tabAP) await LoadAPAsync();
                else if (_tabs.SelectedTab == _tabWO) await LoadWOAsync();
            };
        }

        private async Task InitAsync()
        {
            await LoadSalesAsync(); // первую вкладку грузим сразу
        }

        // ------- loaders (SELECT * FROM views) -------
        private async Task LoadSalesAsync()
        {
            const string sql = @"SELECT * FROM rpt.""vw_Sales"" ORDER BY 1;";
            await LoadDynamicAsync(_sales.Grid, sql);
        }

        private async Task LoadPurchAsync()
        {
            const string sql = @"SELECT * FROM rpt.""vw_Purchases"" ORDER BY 1;";
            await LoadDynamicAsync(_purch.Grid, sql);
        }

        private async Task LoadARAsync()
        {
            const string sql = @"SELECT * FROM rpt.""vw_AR_Aging"" ORDER BY 1;";
            await LoadDynamicAsync(_ar.Grid, sql);
        }

        private async Task LoadAPAsync()
        {
            const string sql = @"SELECT * FROM rpt.""vw_AP_Aging"" ORDER BY 1;";
            await LoadDynamicAsync(_ap.Grid, sql);
        }

        private async Task LoadWOAsync()
        {
            const string sql = @"SELECT * FROM rpt.""vw_WO_Summary"" ORDER BY 1;";
            await LoadDynamicAsync(_wo.Grid, sql);
        }

        private async Task LoadDynamicAsync(DataGridView grid, string sql, object? args = null)
        {
            try
            {
                grid.AutoGenerateColumns = true;
                var rows = await _session.Sql.QueryAsync<dynamic>(sql, args);
                grid.DataSource = rows.ToList(); // Expando-объекты — грид сам построит колонки
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки отчёта:\n" + ex.Message, "Отчёты",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ------- helper block with grid + toolbar -------
        private sealed class GridBlock
        {
            public Panel Host { get; }
            public Panel Top { get; }
            public Button BtnRefresh { get; }
            public Button BtnExport { get; }
            public DataGridView Grid { get; }

            public GridBlock(string refreshText, string exportText)
            {
                Host = new Panel { Dock = DockStyle.Fill };
                Top = new Panel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8) };

                BtnRefresh = new AutoService.App.Controls.PrimaryButton { Text = refreshText, Width = 110 };
                BtnExport = new AutoService.App.Controls.PrimaryButton { Text = exportText, Width = 130 };

                var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
                bar.Controls.Add(BtnRefresh);
                bar.Controls.Add(BtnExport);
                Top.Controls.Add(bar);

                Grid = new DataGridView
                {
                    Dock = DockStyle.Fill,
                    ReadOnly = true,
                    AllowUserToAddRows = false,
                    SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                    MultiSelect = false,
                    AutoGenerateColumns = true
                };

                Host.Controls.Add(Grid);
                Host.Controls.Add(Top);
            }
        }
    }
}
