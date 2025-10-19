using System;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using AutoService.App.Reports;
using Microsoft.Extensions.Configuration;
using Npgsql;
using static AutoService.App.Reports.ReportApi;

namespace AutoService.App
{
    internal static class Program
    {
        public static IConfiguration Configuration { get; private set; } = null!;

        [STAThread]
        static void Main()
        {
            // 1) Конфигурация
            var cfg = new ConfigurationBuilder()
                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
#if DEBUG
                .AddJsonFile("appsettings.Development.json", optional: true, reloadOnChange: true)
#endif
                .AddUserSecrets(typeof(Program).Assembly, optional: true)
                .Build();
            Configuration = cfg;

            // 2) Локаль
            var ci = new CultureInfo("ru-RU");
            Thread.CurrentThread.CurrentCulture = ci;
            Thread.CurrentThread.CurrentUICulture = ci;

            // 3) WinForms bootstrap
            ApplicationConfiguration.Initialize();
            ThemeManager.InitLight();

            try
            {
                using var login = new LoginForm();
                var dlg = login.ShowDialog();
                if (dlg != DialogResult.OK || login.Result == null)
                    return;

                var csb = new NpgsqlConnectionStringBuilder
                {
                    Host = login.Result.Host,
                    Port = login.Result.Port,
                    Database = login.Result.Database,
                    Username = login.Result.Username,
                    Password = login.Result.Password,
                    Pooling = true,
                    IncludeErrorDetail = true,
                    ApplicationName = "AutoService.App",
                    SslMode = SslMode.Prefer,
                    TrustServerCertificate = false,
                    SearchPath = "ref,doc,inv,rpt,audit,public"
                };
                ReportApi.Brand = new BrandInfo
                {
                    AppTitle = "AutoService",
                    OrgName = "ООО «Ромашка-Сервис»",
                    Address = "г. ..., ул. ..., д. 1",
                    Phone = "+7 (900) 000-00-00",
                    Email = "info@example.com",
                    Inn = "7700000000",
                    Kpp = "770001001"
                    // LogoBase64 = ... при необходимости
                };

                var userLabel = $"{login.Result.Username}@{login.Result.Host}:{login.Result.Port}/{login.Result.Database}";

                var session = new SessionContext();
                // Было await — теперь синхронный блокирующий вызов
                session.InitializeAsync(csb.ConnectionString, userLabel).GetAwaiter().GetResult();

                Application.Run(new MainForm(session));
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Критическая ошибка запуска:\n{ex.Message}",
                    "AutoService — ошибка",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }
}
