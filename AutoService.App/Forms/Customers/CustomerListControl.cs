using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

using AutoService.App.Utils;
namespace AutoService.App.Forms.Customers
{
    public sealed class CustomerListControl : UserControl
    {
        private readonly SessionContext _session;

        // ---- UI ----
        private readonly Panel _top = new() { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8) };
        private readonly TextBox _tbSearch = new() { PlaceholderText = "Поиск (имя/телефон/e-mail)…", Width = 320 };
        private readonly Button _btnRefresh = new() { Text = "Обновить", Width = 100, Margin = new Padding(8, 8, 0, 8) };
        private readonly Button _btnAdd = new() { Text = "Добавить", Width = 100, Margin = new Padding(8, 8, 0, 8) };
        private readonly Button _btnEdit = new() { Text = "Изменить", Width = 100, Margin = new Padding(8, 8, 0, 8) };
        private readonly Button _btnDel = new() { Text = "Удалить", Width = 100, Margin = new Padding(8, 8, 0, 8) };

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

        // ---- Модель ----
        private sealed class CustomerRow
        {
            public Guid CustomerId { get; set; }
            public string Name { get; set; } = "";
            public string? Phone { get; set; }
            public string? Email { get; set; }
            public string? TaxNumber { get; set; }
            public int Vehicles { get; set; }
        }

        // ---- Событие выбора клиента ----
        public event EventHandler<Guid>? CustomerChosen;

        public Guid? SelectedCustomerId =>
            _bs.Current is CustomerRow r ? r.CustomerId : null;

        public CustomerListControl(SessionContext session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            Dock = DockStyle.Fill;

            BuildUi();
            WireEvents();

            _ = LoadDataAsync(); // стартовая загрузка
        }

        private void BuildUi()
        {
            var left = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 520, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            left.Controls.Add(_tbSearch);
            left.Controls.Add(_btnRefresh);

            var right = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 330, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            right.Controls.Add(_btnDel);
            right.Controls.Add(_btnEdit);
            right.Controls.Add(_btnAdd);

            _top.Controls.Add(left);
            _top.Controls.Add(right);
            Controls.Add(_grid);
            Controls.Add(_top);

            _grid.DataSource = _bs;

            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(CustomerRow.Name), HeaderText = "Имя", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(CustomerRow.Phone), HeaderText = "Телефон", Width = 120 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(CustomerRow.Email), HeaderText = "E-mail", Width = 160 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(CustomerRow.TaxNumber), HeaderText = "ИНН/Tax#", Width = 110 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(CustomerRow.Vehicles), HeaderText = "ТС", Width = 60, DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight } });
        }

        private void WireEvents()
        {
            _btnRefresh.Click += async (_, __) => await LoadDataAsync();
            _tbSearch.TextChanged += async (_, __) => await LoadDataAsync();

            _btnAdd.Click += async (_, __) => await AddAsync();
            _btnEdit.Click += async (_, __) => await EditAsync();
            _btnDel.Click += async (_, __) => await DeleteAsync();

            _grid.CellDoubleClick += (_, __) => RaiseChosen();
            _grid.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = true; RaiseChosen(); }
                if (e.Control && e.KeyCode == Keys.F) { _tbSearch.Focus(); _tbSearch.SelectAll(); }
            };
        }

        private void RaiseChosen()
        {
            if (_bs.Current is CustomerRow row)
                CustomerChosen?.Invoke(this, row.CustomerId);
        }

        // ------------------- Data -------------------

        public async Task LoadDataAsync()
        {
            try
            {
                string? q = string.IsNullOrWhiteSpace(_tbSearch.Text) ? null : _tbSearch.Text.Trim();

                const string sql = @"
SELECT
  c.""CustomerID""   AS ""CustomerId"",
  c.""Name""         AS ""Name"",
  c.""Phone""        AS ""Phone"",
  c.""Email""        AS ""Email"",
  c.""TaxNumber""    AS ""TaxNumber"",
  COALESCE(v.cnt,0)  AS ""Vehicles""
FROM ref.""Customer"" c
LEFT JOIN (
  SELECT ""CustomerID"", COUNT(*) AS cnt
  FROM ref.""Vehicle""
  GROUP BY ""CustomerID""
) v ON v.""CustomerID"" = c.""CustomerID""
WHERE (@q IS NULL
       OR c.""Name"" ILIKE '%'||@q||'%'
       OR c.""Phone"" ILIKE '%'||@q||'%'
       OR c.""Email"" ILIKE '%'||@q||'%')
ORDER BY c.""Name"";";

                var rows = await _session.Sql.QueryAsync<CustomerRow>(sql, new { q });
                _bs.DataSource = rows.ToList();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка загрузки клиентов:\n{ex.Message}", "Клиенты", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task AddAsync()
        {
            var dlg = new CustomerEditDialog();
            if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
            {
                try
                {
                    const string ins = @"
INSERT INTO ref.""Customer"" (""CustomerID"", ""Name"", ""Phone"", ""Email"", ""TaxNumber"")
VALUES (gen_random_uuid(), @Name, @Phone, @Email, @TaxNumber);";
                    await _session.Sql.ExecuteAsync(ins, dlg.Dto);
                    await LoadDataAsync();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Не удалось добавить клиента:\n{ex.Message}", "Клиенты", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private async Task EditAsync()
        {
            if (_bs.Current is not CustomerRow row) return;

            var dlg = new CustomerEditDialog(new CustomerEditDto
            {
                CustomerId = row.CustomerId,
                Name = row.Name,
                Phone = row.Phone,
                Email = row.Email,
                TaxNumber = row.TaxNumber
            });

            if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
            {
                try
                {
                    const string upd = @"
UPDATE ref.""Customer""
SET ""Name""=@Name, ""Phone""=@Phone, ""Email""=@Email, ""TaxNumber""=@TaxNumber
WHERE ""CustomerID""=@CustomerId;";
                    await _session.Sql.ExecuteAsync(upd, dlg.Dto);
                    await LoadDataAsync();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Не удалось сохранить клиента:\n{ex.Message}", "Клиенты", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private async Task DeleteAsync()
        {
            if (_bs.Current is not CustomerRow row) return;
            if (MessageBox.Show($"Удалить клиента «{row.Name}»?", "Клиенты", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            try
            {
                const string del = @"DELETE FROM ref.""Customer"" WHERE ""CustomerID""=@id;";
                await _session.Sql.ExecuteAsync(del, new { id = row.CustomerId });
                await LoadDataAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Удаление невозможно. Возможно, у клиента есть связанные ТС/документы.\n\n" + ex.Message,
                    "Клиенты", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ------------------- Edit dialog -------------------

        private sealed class CustomerEditDialog : Form
        {
            private readonly TextBox _tbName = new() { Width = 320 };
            private readonly TextBox _tbPhone = new() { Width = 200 };
            private readonly TextBox _tbEmail = new() { Width = 260 };
            private readonly TextBox _tbTax = new() { Width = 160 };

            private readonly Button _btnOk = new() { Text = "OK", DialogResult = DialogResult.OK, Width = 90 };
            private readonly Button _btnCancel = new() { Text = "Отмена", DialogResult = DialogResult.Cancel, Width = 90 };

            public CustomerEditDto Dto { get; private set; } = new();

            public CustomerEditDialog(CustomerEditDto? dto = null)
            {
                Text = dto == null ? "Новый клиент" : "Редактирование клиента";
                StartPosition = FormStartPosition.CenterParent;
                Width = 560; Height = 260; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;

                var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
                table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

                void Row(string label, Control ctl)
                {
                    table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    table.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 8, 8, 0) });
                    ctl.Margin = new Padding(0, 4, 0, 4);
                    table.Controls.Add(ctl);
                }

                Row("Имя/Компания", _tbName);
                Row("Телефон", _tbPhone);
                Row("E-mail", _tbEmail);
                Row("ИНН/Tax#", _tbTax);

                var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(12) };
                buttons.Controls.Add(_btnOk);
                buttons.Controls.Add(_btnCancel);

                Controls.Add(buttons);
                Controls.Add(table);

                if (dto != null)
                {
                    _tbName.Text = dto.Name ?? "";
                    _tbPhone.Text = dto.Phone ?? "";
                    _tbEmail.Text = dto.Email ?? "";
                    _tbTax.Text = dto.TaxNumber ?? "";
                    Dto.CustomerId = dto.CustomerId;
                }

                FormClosing += (_, e) =>
                {
                    if (DialogResult != DialogResult.OK) return;
                    if (string.IsNullOrWhiteSpace(_tbName.Text))
                    {
                        MessageBox.Show("Введите имя клиента.", "Клиенты", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        e.Cancel = true; return;
                    }
                    Dto.Name = _tbName.Text.Trim();
                    Dto.Phone = string.IsNullOrWhiteSpace(_tbPhone.Text) ? null : _tbPhone.Text.Trim();
                    Dto.Email = string.IsNullOrWhiteSpace(_tbEmail.Text) ? null : _tbEmail.Text.Trim();
                    Dto.TaxNumber = string.IsNullOrWhiteSpace(_tbTax.Text) ? null : _tbTax.Text.Trim();
                };
            }
        }

        private sealed class CustomerEditDto
        {
            public Guid? CustomerId { get; set; }
            public string? Name { get; set; }
            public string? Phone { get; set; }
            public string? Email { get; set; }
            public string? TaxNumber { get; set; }
        }
    }
}

