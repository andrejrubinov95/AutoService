using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MaterialSkin.Controls;
using Npgsql;

namespace AutoService.App
{
    public sealed class LoginForm : MaterialForm
    {
        // Результат логина (вернём в Program/MainForm)
        public DbLoginSettings? Result { get; private set; }

        // UI
        private readonly TextBox _tbHost = new() { Text = "localhost" };
        private readonly TextBox _tbPort = new() { Text = "5432" };
        private readonly TextBox _tbDb   = new() { Text = "autoservice" };
        private readonly TextBox _tbUser = new();
        private readonly TextBox _tbPass = new() { UseSystemPasswordChar = true };
        private readonly CheckBox _chkRemember = new() { Text = "Запомнить" };
        private readonly MaterialButton _btnLogin = new() { Text = "Войти" };
        private readonly MaterialButton _btnCancel = new() { Text = "Отмена" };
        private readonly Label _lblError = new() { AutoSize = true, ForeColor = System.Drawing.Color.Firebrick };

        private static string SavePath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AutoService", "login.json");

        public LoginForm()
        {
            Text = "Вход — AutoService";
            Width = 520;
            Height = 420;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            ThemeManager.Attach(this);

            BuildLayout();
            LoadRemembered();

            _btnLogin.Click += async (_, __) => await DoLoginAsync();
            _btnCancel.Click += (_, __) => { DialogResult = DialogResult.Cancel; Close(); };

            Shown += (_, __) => _tbUser.Focus();
            AcceptButton = _btnLogin;
            CancelButton = _btnCancel;
        }

        private void BuildLayout()
        {
            // Простая таблица 2 колонки
            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 8,
                Padding = new Padding(24, 80, 24, 16)
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));

            void AddRow(string label, Control input)
            {
                var lbl = new MaterialLabel { Text = label, Dock = DockStyle.Fill };
                input.Dock = DockStyle.Fill;
                table.Controls.Add(lbl);
                table.Controls.Add(input);
            }

            AddRow("Сервер", _tbHost);
            AddRow("Порт",   _tbPort);
            AddRow("База",   _tbDb);
            AddRow("Логин",  _tbUser);
            AddRow("Пароль", _tbPass);

            // чекбокс
            table.Controls.Add(new Label()); // пустая ячейка слева
            _chkRemember.Dock = DockStyle.Left;
            table.Controls.Add(_chkRemember);

            // ошибка
            table.Controls.Add(new Label());
            _lblError.Dock = DockStyle.Fill;
            table.Controls.Add(_lblError);

            // кнопки
            var panelButtons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                Dock = DockStyle.Fill
            };
            panelButtons.Controls.Add(_btnLogin);
            panelButtons.Controls.Add(_btnCancel);

            table.Controls.Add(new Label());
            table.Controls.Add(panelButtons);

            Controls.Add(table);
        }

        private void LoadRemembered()
        {
            try
            {
                if (File.Exists(SavePath))
                {
                    var json = File.ReadAllText(SavePath);
                    var s = JsonSerializer.Deserialize<DbLoginSettings>(json);
                    if (s != null)
                    {
                        _tbHost.Text = s.Host ?? "localhost";
                        _tbPort.Text = s.Port.ToString();
                        _tbDb.Text   = s.Database ?? "autoservice";
                        _tbUser.Text = s.Username ?? "";
                        _tbPass.Text = s.Password ?? "";
                        _chkRemember.Checked = true;
                    }
                }
            }
            catch
            {
                // игнорируем поврежденный файл
            }
        }

        private async Task DoLoginAsync()
        {
            _lblError.Text = "";
            var host = _tbHost.Text.Trim();
            var db   = _tbDb.Text.Trim();
            var user = _tbUser.Text.Trim();
            var pass = _tbPass.Text; // не тримим пароль
            var portOk = int.TryParse(_tbPort.Text.Trim(), out var port) && port > 0;

            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(db) ||
                string.IsNullOrEmpty(user) || string.IsNullOrEmpty(pass) || !portOk)
            {
                _lblError.Text = "Проверьте введённые данные.";
                return;
            }

            SetBusy(true);
            try
            {
                // Пробуем реальное подключение Npgsql (DB-auth)
                var csb = new NpgsqlConnectionStringBuilder
                {
                    Host = host,
                    Port = port,
                    Database = db,
                    Username = user,
                    Password = pass,
                    Pooling = true,
                    IncludeErrorDetail = true,
                    ApplicationName = "AutoService.App",
                    SslMode = SslMode.Prefer,
                    TrustServerCertificate = false,
                    SearchPath = "ref,doc,inv,rpt,audit,public"
                };

                await using (var conn = new NpgsqlConnection(csb.ConnectionString))
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await conn.OpenAsync(cts.Token);
                    // Успех — закрываем
                    await conn.CloseAsync();
                }

                // Сохраняем/очищаем Remember
                if (_chkRemember.Checked)
                {
                    var cfg = new DbLoginSettings
                    {
                        Host = host, Port = port, Database = db, Username = user, Password = pass
                    };
                    Directory.CreateDirectory(Path.GetDirectoryName(SavePath)!);
                    File.WriteAllText(SavePath, JsonSerializer.Serialize(cfg));
                }
                else
                {
                    if (File.Exists(SavePath)) File.Delete(SavePath);
                }

                // Вернём результат наверх
                Result = new DbLoginSettings
                {
                    Host = host, Port = port, Database = db, Username = user, Password = pass
                };

                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                _lblError.Text = ex.Message;
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetBusy(bool busy)
        {
            _btnLogin.Enabled = !busy;
            _btnCancel.Enabled = !busy;
            _tbHost.Enabled = _tbPort.Enabled = _tbDb.Enabled = _tbUser.Enabled = _tbPass.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
        }
    }

    /// <summary>Параметры подключения, которые возвращает LoginForm при успехе.</summary>
    public sealed class DbLoginSettings
    {
        public string Host { get; init; } = "localhost";
        public int    Port { get; init; } = 5432;
        public string Database { get; init; } = "autoservice";
        public string Username { get; init; } = "";
        public string Password { get; init; } = "";
    }
}
