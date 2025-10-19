using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MaterialSkin.Controls;

namespace AutoService.App
{
    public sealed partial class MainForm : MaterialForm
    {
        // ---------- deps ----------
        private readonly SessionContext _session;

        // ---------- UI ----------
        private readonly ListBox _nav = new()
        {
            Dock = DockStyle.Left,
            Width = 220
        };
        private readonly Panel _content = new() { Dock = DockStyle.Fill, BackColor = Color.White };
        private readonly StatusStrip _status = new() { SizingGrip = false };
        private readonly ToolStripStatusLabel _stsUser = new("—");
        private readonly ToolStripStatusLabel _stsRoles = new("—");
        private readonly Dictionary<string, Control> _pageCache = new();

        // Имена пунктов (фиксируем порядок)
        private const string KEY_DASH = "Dashboard";
        private const string KEY_WO = "Заказы-наряды";
        private const string KEY_CR = "Клиенты/ТС";
        private const string KEY_STK = "Склад/Остатки";
        private const string KEY_AP = "Закупки (AP)";
        private const string KEY_AR = "Продажи (AR)";
        private const string KEY_RPT = "Отчёты";
        private const string KEY_ADM = "Администрирование";

        // Карта доступов: пункт меню -> роли, которым он виден
        private readonly Dictionary<string, string[]> _navRoleMap = new()
        {
            [KEY_DASH] = Array.Empty<string>(), // доступ всем
            [KEY_WO] = new[] { "role_service", "role_admin" },
            [KEY_CR] = new[] { "role_service", "role_ar", "role_admin" },
            [KEY_STK] = new[] { "role_store", "role_read", "role_service", "role_ap", "role_ar", "role_admin" },
            [KEY_AP] = new[] { "role_ap", "role_admin" },
            [KEY_AR] = new[] { "role_ar", "role_admin" },
            [KEY_RPT] = new[] { "role_read", "role_service", "role_store", "role_ap", "role_ar", "role_admin" },
            [KEY_ADM] = new[] { "role_admin" }
        };

        public MainForm(SessionContext session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));

            Text = "AutoService";
            MinimumSize = new Size(1100, 700);
            StartPosition = FormStartPosition.CenterScreen;

            ThemeManager.Attach(this);
            BuildLayout();

            // Инициализация из сессии + подписка на изменение ролей
            Shown += (_, __) => InitializeFromSession();
            _session.RolesChanged += (_, __) => InitializeFromSession();
        }

        // -------------------- UI построение --------------------

        private void ShowControl(string key, Func<Control> factory)
        {
            _content.SuspendLayout();
            _content.Controls.Clear();
            if (!_pageCache.TryGetValue(key, out var ctl) || ctl.IsDisposed)
            {
                ctl = factory();
                _pageCache[key] = ctl;
            }
            _content.Controls.Add(ctl);
            _content.ResumeLayout();
        }

        private void BuildLayout()
        {
            // Навигация — базовый порядок; фильтр по ролям применим после инициализации
            _nav.Items.AddRange(new object[]
            {
                KEY_DASH, KEY_WO, KEY_CR, KEY_STK, KEY_AP, KEY_AR, KEY_RPT, KEY_ADM
            });
            _nav.Font = new Font("Segoe UI", 10.5f);
            _nav.SelectedIndexChanged += (_, __) =>
            {
                if (_nav.SelectedItem is string key) ShowPage(key);
            };

            // Статусбар
            _status.Items.Add(new ToolStripStatusLabel("Пользователь:"));
            _status.Items.Add(_stsUser);
            _status.Items.Add(new ToolStripStatusLabel("   Роли:"));
            _status.Items.Add(_stsRoles);

            Controls.Add(_content);
            Controls.Add(_nav);
            Controls.Add(_status);

            // Первая страница по умолчанию
            _nav.SelectedItem = KEY_DASH;
        }

        private Control MakePage(string title, string? subtitle = null)
        {
            var host = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            var h = new MaterialLabel
            {
                Text = title,
                Font = new Font("Segoe UI Semibold", 16f, FontStyle.Bold),
                Dock = DockStyle.Top,
                Padding = new Padding(16),
                AutoSize = true
            };
            host.Controls.Add(h);

            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                var sub = new MaterialLabel
                {
                    Text = subtitle,
                    Dock = DockStyle.Top,
                    Padding = new Padding(16, 0, 16, 16),
                    AutoSize = true
                };
                host.Controls.Add(sub);
                sub.BringToFront();
            }

            return host;
        }

        private void ShowPage(string key)
        {
            _content.Controls.Clear();

            switch (key)
            {
                case KEY_DASH:
                    // >>> тут подключаем рабочий Dashboard <<<
                    RequireRoleOrWarn(_navRoleMap[KEY_DASH]); // для единообразия
                    ShowControl(KEY_DASH, () =>
                    {
                        var dash = new AutoService.App.Forms.Dashboard.DashboardControl(_session)
                        {
                            Dock = DockStyle.Fill
                        };
                        return dash;
                    });
                    break;

                case KEY_WO:
                    RequireRoleOrWarn(_navRoleMap[KEY_WO]);
                    ShowControl(KEY_WO, () =>
                    {
                        var c = new AutoService.App.Forms.WorkOrders.WoListControl(_session) { Dock = DockStyle.Fill };
                        return c;
                    });
                    break;

                case KEY_CR:
                    RequireRoleOrWarn(_navRoleMap[KEY_CR]);
                    ShowControl(KEY_CR, () =>
                    {
                        var list = new AutoService.App.Forms.Customers.CustomerListControl(_session)
                        {
                            Dock = DockStyle.Fill
                        };

                        // Открыть карточку клиента и по закрытии обновить список
                        list.CustomerChosen += async (_, customerId) =>
                        {
                            using (var dlg = new AutoService.App.Forms.Customers.CustomerEditorForm(_session, customerId))
                            {
                                dlg.ShowDialog(this);
                            }
                            await list.LoadDataAsync();
                        };

                        return list;
                    });
                    break;

                case KEY_STK:
                    RequireRoleOrWarn(_navRoleMap[KEY_STK]);
                    ShowControl(KEY_STK, () =>
                    {
                        var s = new AutoService.App.Forms.Inventory.StockViewControl(_session) { Dock = DockStyle.Fill };
                        return s;
                    });
                    break;

                case KEY_AP:
                    RequireRoleOrWarn(_navRoleMap[KEY_AP]);
                    ShowControl(KEY_AP, () =>
                    {
                        var p = new AutoService.App.Forms.Purchase.PoListControl(_session) { Dock = DockStyle.Fill };
                        return p;
                    });
                    break;

                case KEY_AR:
                    RequireRoleOrWarn(_navRoleMap[KEY_AR]);
                    ShowControl(KEY_AR, () =>
                    {
                        var ar = new AutoService.App.Forms.Sales.CustomerInvoiceListControl(_session) { Dock = DockStyle.Fill };
                        return ar;
                    });
                    break;

                case KEY_RPT:
                    RequireRoleOrWarn(_navRoleMap[KEY_RPT]);
                    ShowControl(KEY_RPT, () =>
                    {
                        // Встраиваем ReportHostForm внутрь панели (_content)
                        var frm = new AutoService.App.Forms.Reports.ReportHostForm(_session)
                        {
                            TopLevel = false,
                            FormBorderStyle = FormBorderStyle.None,
                            Dock = DockStyle.Fill
                        };
                        frm.Show(); // обязательно вызвать Show() для немодальной встроенной формы
                        return frm;
                    });
                    break;

                case KEY_ADM:
                    RequireRoleOrWarn(_navRoleMap[KEY_ADM]);
                    ShowControl(KEY_ADM, () =>
                    {
                        var frm = new AutoService.App.Forms.Admin.NsiEditorForm(_session)
                        {
                            TopLevel = false,
                            FormBorderStyle = FormBorderStyle.None,
                            Dock = DockStyle.Fill
                        };
                        frm.Show();
                        return frm;
                    });
                    break;
            }
        }

        private void RequireRoleOrWarn(IEnumerable<string> requiredRoles)
        {
            if (AccessGuard.IsAllowed(_session.Roles, requiredRoles is string[] arr ? arr : new List<string>(requiredRoles).ToArray()))
                return;

            _content.Controls.Add(MakePage("Доступ ограничен", "У вас нет прав на этот раздел."));
        }

        // -------------------- Инициализация из сессии --------------------

        private void InitializeFromSession()
        {
            // Статусная строка
            _stsUser.Text = $"{_session.CurrentUser}  [{_session.UserLabel}]";
            _stsRoles.Text = string.Join(", ", _session.Roles);

            // Навигация — отфильтровать по ролям
            AccessGuard.FilterListBoxByRoles(_nav, _session.Roles, _navRoleMap);

            // Переключиться на Dashboard, если текущий пункт исчез
            if (_nav.SelectedItem is not string key || !_nav.Items.Contains(key))
                _nav.SelectedItem = KEY_DASH;

            // Отрисовать текущую страницу
            if (_nav.SelectedItem is string k) ShowPage(k);
        }
    }
}
