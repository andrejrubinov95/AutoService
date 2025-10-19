using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using MaterialSkin.Controls;

using AutoService.Data;            // IArRepository, ArRepository
using AutoService.App.Utils;       // ThemeManager, SessionContext

namespace AutoService.App.Forms.WorkOrders
{
    /// <summary>
    /// Мастер выставления счёта по существующему WorkOrder.
    /// Поддерживает режим выбора наряда, если он не передан в конструктор.
    /// Требует права AR (или admin).
    /// </summary>
    public sealed class WoInvoiceWizard : MaterialForm
    {
        private readonly SessionContext _session;
        private readonly IArRepository _arRepo;

        // Рабочие идентификаторы (могут быть не заданы на старте → режим выбора)
        private Guid _woId;
        private Guid _customerId;
        private string? _woNumber;
        private DateTime? _woDate;
        private bool _woResolved; // когда true — выбран/задан валидный наряд

        // -------- UI --------
        private readonly TableLayoutPanel _root = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        private readonly Panel _pHeader = new() { Dock = DockStyle.Top, Height = 120, Padding = new Padding(16) };
        private readonly Panel _pBody = new() { Dock = DockStyle.Fill, Padding = new Padding(16) };
        private readonly Panel _pFooter = new() { Dock = DockStyle.Bottom, Height = 64, Padding = new Padding(12) };

        // Header
        private readonly MaterialLabel _lblTitle = new() { Text = "Выставление счёта по наряду", AutoSize = true };
        private readonly MaterialLabel _lblWO = new() { Text = "Наряд: —", AutoSize = true };

        // Блок выбора наряда (виден, если _woResolved == false)
        private readonly TextBox _tbFindWo = new() { Width = 220, PlaceholderText = "Номер наряда (WONumber)" };
        private readonly MaterialButton _btnFindWo = new() { Text = "Найти", Width = 110 };

        // Параметры счёта
        private readonly TextBox _tbInvNumber = new() { Width = 220, PlaceholderText = "Номер (опционально)" };
        private readonly DateTimePicker _dtInvDate = new() { Format = DateTimePickerFormat.Short, Width = 140 };
        private readonly TextBox _tbNotes = new() { Width = 420, Height = 60, Multiline = true, PlaceholderText = "Комментарий (опционально)" };

        // Итоги
        private readonly GroupBox _grpSummary = new() { Text = "Сводка по наряду", Width = 520, Height = 140 };
        private readonly Label _lblLaborSum = new() { AutoSize = true, Text = "Работы: 0,00" };
        private readonly Label _lblPartsSum = new() { AutoSize = true, Text = "Запчасти: 0,00" };
        private readonly Label _lblTaxSum = new() { AutoSize = true, Text = "Налог: 0,00" };
        private readonly Label _lblTotal = new() { AutoSize = true, Font = new Font("Segoe UI Semibold", 11f, FontStyle.Bold), Text = "Итого к оплате: 0,00" };

        // Footer
        private readonly MaterialButton _btnCreate = new() { Text = "Создать счёт", Dock = DockStyle.Right, Width = 160 };
        private readonly MaterialButton _btnCancel = new() { Text = "Отмена", Dock = DockStyle.Right, Width = 120 };

        // Результат
        public CustomerInvoiceDto? ResultInvoice { get; private set; }

        // --- Конструкторы ----------------------------------------------------

        // Вызов из списков — только сессия: откроется режим выбора наряда.
        public WoInvoiceWizard(SessionContext session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _arRepo = new ArRepository(_session.Sql);
            InitShell();
            SetSelectModeUI(true);
        }

        // Вызов с известным WO — клиент подтянется из БД.
        public WoInvoiceWizard(SessionContext session, Guid woId)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _arRepo = new ArRepository(_session.Sql);
            _woId = woId;

            InitShell();
            _ = ResolveWorkOrderByIdAsync(_woId);
        }

        // Полностью заданный вариант.
        public WoInvoiceWizard(SessionContext session, Guid woId, Guid customerId, string? woNumber = null, DateTime? woDate = null)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _arRepo = new ArRepository(_session.Sql);

            _woId = woId;
            _customerId = customerId;
            _woNumber = woNumber;
            _woDate = woDate;
            _woResolved = true;

            InitShell();
            UpdateWoHeader();
            Shown += async (_, __) => await LoadSummaryAsync();
        }

        // --- Инициализация каркаса/верстка ----------------------------------

        private void InitShell()
        {
            Text = "Мастер: счёт клиенту";
            MinimumSize = new Size(820, 520);
            StartPosition = FormStartPosition.CenterParent;

            ThemeManager.Attach(this);
            BuildLayout();

            _btnCancel.Click += (_, __) => { DialogResult = DialogResult.Cancel; Close(); };
            _btnCreate.Click += async (_, __) => await CreateInvoiceAsync();

            _dtInvDate.Value = DateTime.Today;
            _btnCreate.Enabled = false; // пока WO не выбран
        }

        private void BuildLayout()
        {
            Controls.Add(_root);
            _root.Controls.Add(_pHeader);
            _root.Controls.Add(_pBody);
            _root.Controls.Add(_pFooter);

            // ----- Header -----
            var head = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
            head.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            head.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            head.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            head.Controls.Add(_lblTitle, 0, 0);
            head.Controls.Add(_lblWO, 0, 1);

            // строка выбора WO
            var pick = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            pick.Controls.Add(new MaterialLabel { Text = "Номер наряда:", AutoSize = true, Margin = new Padding(0, 8, 8, 0) });
            pick.Controls.Add(_tbFindWo);
            pick.Controls.Add(_btnFindWo);
            head.Controls.Add(pick, 0, 2);

            _pHeader.Controls.Add(head);

            _btnFindWo.Click += async (_, __) => await ResolveWorkOrderByNumberAsync();

            // ----- Body -----
            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));

            // Форма параметров
            var form = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            void Row(string label, Control ctl)
            {
                form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                form.Controls.Add(new MaterialLabel { Text = label, AutoSize = true, Margin = new Padding(0, 8, 8, 0) });
                ctl.Margin = new Padding(0, 4, 0, 4);
                form.Controls.Add(ctl);
            }
            Row("Дата счёта", _dtInvDate);
            Row("Номер", _tbInvNumber);
            Row("Комментарий", _tbNotes);

            // Сводка
            var sv = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
            sv.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            sv.Controls.Add(_lblLaborSum);
            sv.Controls.Add(_lblPartsSum);
            sv.Controls.Add(_lblTaxSum);
            sv.Controls.Add(new Label { Height = 8 });
            sv.Controls.Add(_lblTotal);
            _grpSummary.Controls.Add(sv);

            body.Controls.Add(form, 0, 0);
            body.Controls.Add(_grpSummary, 1, 0);
            _pBody.Controls.Add(body);

            // ----- Footer -----
            _pFooter.Controls.Add(_btnCreate);
            _pFooter.Controls.Add(_btnCancel);
        }

        private void SetSelectModeUI(bool selecting)
        {
            // В режиме выбора блок параметров остаётся доступен,
            // но создать счёт нельзя, пока не выберем валидный WO.
            _btnCreate.Enabled = !selecting;
        }

        private void UpdateWoHeader()
        {
            if (_woResolved)
            {
                var tail = _woDate.HasValue ? $" от {_woDate:dd.MM.yyyy}" : "";
                var title = string.IsNullOrWhiteSpace(_woNumber) ? _woId.ToString() : _woNumber;
                _lblWO.Text = $"Наряд: {title}{tail}";
                SetSelectModeUI(false);
            }
            else
            {
                _lblWO.Text = "Наряд: — (выберите по номеру)";
                SetSelectModeUI(true);
            }
        }

        // --- Загрузка сводки -------------------------------------------------

        private async Task LoadSummaryAsync()
        {
            try
            {
                const string sumsSql = @"
WITH labor AS (
  SELECT
    COALESCE(sum(l.""LineTotal""),0)::numeric(18,2) AS amount,
    COALESCE(sum(ref.tax_calc(s.taxrateid, l.""LineTotal"")),0)::numeric(18,2) AS tax
  FROM doc.""WOLabor"" l
  JOIN ref.serviceoperation s ON s.serviceid = l.""ServiceID""
  WHERE l.""WOID"" = @WOId
),
parts AS (
  SELECT
    COALESCE(sum(p.""LineTotal""),0)::numeric(18,2) AS amount,
    COALESCE(sum(ref.tax_calc(pr.taxrateid, p.""LineTotal"")),0)::numeric(18,2) AS tax
  FROM doc.""WOPart"" p
  JOIN ref.part pr ON pr.partid = p.""PartID""
  WHERE p.""WOID"" = @WOId
)
SELECT
  labor.amount AS labor,
  parts.amount AS parts,
  (labor.tax + parts.tax) AS tax
FROM labor, parts;";

                var row = await _session.Sql.QuerySingleAsync<(decimal labor, decimal parts, decimal tax)>(
                    sumsSql, new { WOId = _woId });

                var total = row.labor + row.parts + row.tax;
                _lblLaborSum.Text = $"Работы: {row.labor:N2}";
                _lblPartsSum.Text = $"Запчасти: {row.parts:N2}";
                _lblTaxSum.Text = $"Налог: {row.tax:N2}";
                _lblTotal.Text = $"Итого к оплате: {total:N2}";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка получения сводки по наряду:\n{ex.Message}",
                    "Счёт", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // --- Резолв наряда ---------------------------------------------------

        private async Task ResolveWorkOrderByNumberAsync()
        {
            var num = _tbFindWo.Text?.Trim();
            if (string.IsNullOrWhiteSpace(num))
            {
                MessageBox.Show("Введите номер наряда (WONumber).", "Счёт",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                // Ищем по БАЗОВОЙ таблице в нижнем регистре — устойчиво к регистру объектов.
                const string sql = @"
SELECT woid, customerid, wonumber, wodate
FROM doc.workorder
WHERE wonumber = @num
LIMIT 1;";

                var row = await _session.Sql.QuerySingleOrDefaultAsync<(Guid woid, Guid customerid, string wonumber, DateTime wodate)>(sql, new { num });
                if (row.woid == Guid.Empty)
                {
                    MessageBox.Show($"Наряд с номером '{num}' не найден.", "Счёт",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                _woId = row.woid;
                _customerId = row.customerid;
                _woNumber = row.wonumber;
                _woDate = row.wodate;
                _woResolved = true;

                UpdateWoHeader();
                await LoadSummaryAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка поиска наряда:\n{ex.Message}", "Счёт",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task ResolveWorkOrderByIdAsync(Guid woId)
        {
            try
            {
                const string sql = @"
SELECT woid, customerid, wonumber, wodate
FROM doc.workorder
WHERE woid = @id
LIMIT 1;";

                var row = await _session.Sql.QuerySingleOrDefaultAsync<(Guid woid, Guid customerid, string wonumber, DateTime wodate)>(sql, new { id = woId });
                if (row.woid == Guid.Empty)
                {
                    MessageBox.Show($"Наряд {woId} не найден.", "Счёт",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _woResolved = false;
                    UpdateWoHeader();
                    return;
                }

                _woId = row.woid;
                _customerId = row.customerid;
                _woNumber = row.wonumber;
                _woDate = row.wodate;
                _woResolved = true;

                UpdateWoHeader();
                Shown += async (_, __) => await LoadSummaryAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка получения наряда:\n{ex.Message}", "Счёт",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // --- Создание счёта --------------------------------------------------

        private async Task CreateInvoiceAsync()
        {
            try
            {
                if (!_woResolved)
                {
                    MessageBox.Show("Сначала выберите наряд.", "Счёт",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                _btnCreate.Enabled = false;

                var dto = new CustomerInvoiceCreate(
                    CustInvId: null,
                    CustomerId: _customerId,
                    WOId: _woId,
                    InvNumber: string.IsNullOrWhiteSpace(_tbInvNumber.Text) ? null : _tbInvNumber.Text.Trim(),
                    InvDate: _dtInvDate.Value.Date,
                    Status: "Open",
                    Notes: string.IsNullOrWhiteSpace(_tbNotes.Text) ? null : _tbNotes.Text.Trim()
                );

                var inv = await _arRepo.CreateCustomerInvoiceAsync(dto);
                ResultInvoice = inv;

                MessageBox.Show(
                    $"Счёт создан: {inv.InvNumber} от {inv.InvDate:d}\nСумма: {inv.TotalAmount:N2} (налог {inv.TaxAmount:N2})",
                    "Счёт", MessageBoxButtons.OK, MessageBoxIcon.Information);

                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Не удалось создать счёт:\n{ex.Message}", "Счёт",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _btnCreate.Enabled = _woResolved;
            }
        }
    }
}
