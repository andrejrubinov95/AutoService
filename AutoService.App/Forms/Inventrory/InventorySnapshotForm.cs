using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using MaterialSkin.Controls;
using AutoService.App.Utils;

namespace AutoService.App.Forms.Inventory
{
    public sealed class InventorySnapshotForm : MaterialForm
    {
        private readonly SessionContext _session;
        private bool CanRun => AccessGuard.IsAllowed(_session.Roles, new[] { "role_store", "role_admin" });

        // --- UI ---
        private readonly TableLayoutPanel _root = new() { Dock = DockStyle.Fill, ColumnCount = 1 };

        private readonly Panel _pHeader = new()
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16, 16, 16, 8)
        };

        private readonly Panel _pBody = new() { Dock = DockStyle.Fill, Padding = new Padding(16, 0, 16, 0) };
        private readonly Panel _pFooter = new() { Dock = DockStyle.Bottom, Padding = new Padding(12) };

        private readonly MaterialLabel _lblTitle = new() { Text = "Снимок инвентаризации", AutoSize = true };

        // обычный Label с переносом, чтобы текст не обрезался
        private readonly Label _lblHint = new()
        {
            Text = "Запишет метку пересчёта для всех остатков на выбранный момент времени.",
            AutoSize = true,
            ForeColor = Color.DimGray,
            Margin = new Padding(0, 4, 0, 0),
            MaximumSize = new Size(720, 0)
        };

        private readonly DateTimePicker _dtAt = new()
        {
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "dd.MM.yyyy HH:mm:ss",
            Width = 220,
            ShowUpDown = true
        };

        private readonly Button _btnNow = new() { Text = "Сейчас", Width = 96, Margin = new Padding(8, 0, 0, 0) };
        private readonly MaterialButton _btnRun = new() { Text = "Выполнить", Width = 140 };
        private readonly MaterialButton _btnClose = new() { Text = "Закрыть", Width = 120 };

        private readonly Label _lblResult = new()
        {
            AutoSize = true,
            ForeColor = Color.IndianRed,
            Padding = new Padding(0, 8, 0, 0),
            MaximumSize = new Size(720, 0) // перенос длинных сообщений
        }; private readonly ProgressBar _progress = new() { Style = ProgressBarStyle.Marquee, Visible = false, Dock = DockStyle.Top, Height = 4, Margin = new Padding(0, 8, 0, 8) };

        public InventorySnapshotForm(SessionContext session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));

            Text = "Инвентаризация — снимок";
            MinimumSize = new Size(680, 300);
            ClientSize = new Size(720, 320);
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            KeyPreview = true;

            ThemeManager.Attach(this);
            BuildUi();
            WireEvents();

            AcceptButton = _btnRun;   // Enter
            CancelButton = _btnClose; // Esc

            Shown += (_, __) => Init();
        }

        private void BuildUi()
        {
            Controls.Add(_root);
            _root.Controls.Add(_pHeader);
            _root.Controls.Add(_pBody);
            _root.Controls.Add(_pFooter);

            // --- Header ---
            var head = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true
            };
            head.Controls.Add(_lblTitle);
            head.Controls.Add(_lblHint);
            _pHeader.Controls.Add(head);

            // --- Body ---
            var row = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 42,
                Padding = new Padding(0, 8, 0, 8),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            row.Controls.Add(new MaterialLabel { Text = "Момент времени:", AutoSize = true, Margin = new Padding(0, 8, 12, 0) });
            row.Controls.Add(_dtAt);
            row.Controls.Add(_btnNow);

            _pBody.Controls.Add(row);
            _pBody.Controls.Add(_progress);
            _pBody.Controls.Add(_lblResult);

            // --- Footer (надёжная раскладка) ---
            var tl = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1
            };
            tl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));   // пружина
            tl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));       // Выполнить
            tl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));       // Закрыть
            tl.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _btnRun.Margin = new Padding(0, 0, 8, 0);
            _btnClose.Margin = new Padding(0);

            tl.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 0); // заполнитель
            tl.Controls.Add(_btnRun, 1, 0);
            tl.Controls.Add(_btnClose, 2, 0);

            _pFooter.Controls.Add(tl);
        }

        private void WireEvents()
        {
            _btnClose.Click += (_, __) => Close();
            _btnNow.Click += (_, __) => _dtAt.Value = DateTime.Now;
            _btnRun.Click += async (_, __) => await RunAsync();

            KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        }

        private void Init()
        {
            _dtAt.Value = DateTime.Now;
            ApplyRights();
        }

        private void ApplyRights()
        {
            var can = CanRun;
            _btnRun.Enabled = can;
            _btnNow.Enabled = can;
            _dtAt.Enabled = can;

            if (!can)
            {
                _lblResult.Text = "Недостаточно прав. Требуется роль склада (role_store) или администратор.";
                _lblResult.ForeColor = Color.IndianRed;
            }
            else
            {
                _lblResult.Text = "";
                _lblResult.ForeColor = Color.DimGray;
            }
        }

        private async Task RunAsync()
        {
            if (!CanRun) return;

            var at = _dtAt.Value;
            if (MessageBox.Show(
                    $"Выполнить снимок инвентаризации на {at:dd.MM.yyyy HH:mm:ss}?\n" +
                    "Операция отметит время пересчёта для всех позиций.",
                    "Инвентаризация", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            try
            {
                SetBusy(true, "Выполняется…");
                await _session.Sql.ExecuteProcAsync("inv.inv_inventory_snapshot", new { p_at = at });

                _lblResult.Text = $"Готово. Снимок установлен: {at:dd.MM.yyyy HH:mm:ss}.";
                _lblResult.ForeColor = Color.ForestGreen;
            }
            catch (Exception ex)
            {
                var msg = ex.GetBaseException().Message;
                _lblResult.Text = "Ошибка: " + msg;
                _lblResult.ForeColor = Color.IndianRed;

                // чтобы точно не потерять детали
                MessageBox.Show(this, ex.ToString(), "Инвентаризация — ошибка",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetBusy(bool busy, string? text = null)
        {
            _progress.Visible = busy;
            _btnRun.Enabled = !busy && CanRun;
            _btnNow.Enabled = !busy && CanRun;
            _dtAt.Enabled = !busy && CanRun;
            if (!string.IsNullOrEmpty(text)) _lblResult.Text = text!;
        }
    }
}
