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
        private readonly Panel _pHeader = new() { Dock = DockStyle.Top, Height = 96, Padding = new Padding(16) };
        private readonly Panel _pBody   = new() { Dock = DockStyle.Fill, Padding = new Padding(16) };
        private readonly Panel _pFooter = new() { Dock = DockStyle.Bottom, Height = 64, Padding = new Padding(12) };

        private readonly MaterialLabel _lblTitle = new() { Text = "Снимок инвентаризации", AutoSize = true };
        private readonly MaterialLabel _lblHint  = new() { Text = "Запишет метку пересчёта для всех остатков на выбранный момент.", AutoSize = true };

        private readonly DateTimePicker _dtAt = new()
        {
            Format = DateTimePickerFormat.Custom,
            CustomFormat = "dd.MM.yyyy HH:mm:ss",
            Width = 180,
            ShowUpDown = true
        };
        private readonly Button _btnNow   = new() { Text = "Сейчас", Width = 90 };
        private readonly MaterialButton _btnRun = new() { Text = "Выполнить", Width = 140 };
        private readonly MaterialButton _btnClose = new() { Text = "Закрыть", Width = 120 };

        private readonly Label _lblResult = new() { AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(0, 8, 0, 0) };
        private readonly ProgressBar _progress = new() { Style = ProgressBarStyle.Marquee, Visible = false };

        public InventorySnapshotForm(SessionContext session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));

            Text = "Инвентаризация — снимок";
            MinimumSize = new Size(520, 280);
            StartPosition = FormStartPosition.CenterParent;

            ThemeManager.Attach(this);
            BuildUi();
            WireEvents();

            Shown += (_, __) => Init();
        }

        private void BuildUi()
        {
            Controls.Add(_root);
            _root.Controls.Add(_pHeader);
            _root.Controls.Add(_pBody);
            _root.Controls.Add(_pFooter);

            // Header
            var head = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            head.Controls.Add(_lblTitle);
            head.Controls.Add(_lblHint);
            _pHeader.Controls.Add(head);

            // Body
            var row = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 42, Padding = new Padding(0, 0, 0, 8) };
            row.Controls.Add(new MaterialLabel { Text = "Момент времени:", AutoSize = true, Margin = new Padding(0, 8, 12, 0) });
            row.Controls.Add(_dtAt);
            row.Controls.Add(_btnNow);
            _pBody.Controls.Add(row);
            _pBody.Controls.Add(_progress);
            _pBody.Controls.Add(_lblResult);

            // Footer
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, Width = 280 };
            buttons.Controls.Add(_btnClose);
            buttons.Controls.Add(_btnRun);
            _pFooter.Controls.Add(buttons);
        }

        private void WireEvents()
        {
            _btnClose.Click += (_, __) => Close();
            _btnNow.Click += (_, __) => _dtAt.Value = DateTime.Now;
            _btnRun.Click += async (_, __) => await RunAsync();
        }

        private void Init()
        {
            _dtAt.Value = DateTime.Now;
            ApplyRights();
        }

        private void ApplyRights()
        {
            _btnRun.Enabled = CanRun;
            _btnNow.Enabled = CanRun;
            _dtAt.Enabled = CanRun;

            if (!CanRun)
            {
                _lblResult.Text = "Недостаточно прав. Требуется роль склада (role_store) или администратор.";
                _lblResult.ForeColor = Color.IndianRed;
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
                SetBusy(true, "Выполняется...");
                // вызываем БД-функцию: inv.inv_inventory_snapshot(p_at timestamptz)
                await _session.Sql.ExecuteProcAsync("inv.inv_inventory_snapshot", new { p_at = at });

                _lblResult.Text = $"Готово. Снимок установлен: {at:dd.MM.yyyy HH:mm:ss}.";
                _lblResult.ForeColor = Color.ForestGreen;
            }
            catch (Exception ex)
            {
                _lblResult.Text = "Ошибка: " + ex.Message;
                _lblResult.ForeColor = Color.IndianRed;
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
            if (!string.IsNullOrEmpty(text))
                _lblResult.Text = text!;
        }
    }
}

