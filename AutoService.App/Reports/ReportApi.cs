// AutoService.App/Reports/ReportApi.cs
using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using AutoService.App.Utils;      // SessionContext, HtmlPreviewForm, TemplateEngine
using AutoService.Data.Reports;  // ReportQueries

namespace AutoService.App.Reports
{
    /// <summary>Публичный API печати/просмотра отчётов.</summary>
    public static class ReportApi
    {
        private static TemplateEngine? _engine;
        internal static TemplateEngine Engine => _engine ??= new TemplateEngine();

        /// <summary>
        /// Реквизиты организации (используются в шаблонах как <c>brand.*</c>).
        /// Это <b>прокси</b> к TemplateEngine.Brand, чтобы тип не дублировать.
        /// </summary>
        public static TemplateEngine.BrandInfo Brand
        {
            get => Engine.Brand;
            set
            {
                // TemplateEngine.Brand — read-only свойство-сущность; копируем поля.
                var src = value ?? new TemplateEngine.BrandInfo();
                var dst = Engine.Brand;

                if (!string.IsNullOrWhiteSpace(src.AppTitle)) dst.AppTitle = src.AppTitle;
                if (!string.IsNullOrWhiteSpace(src.OrgName)) dst.OrgName = src.OrgName;
                if (!string.IsNullOrWhiteSpace(src.Address)) dst.Address = src.Address;
                if (!string.IsNullOrWhiteSpace(src.Phone)) dst.Phone = src.Phone;
                if (!string.IsNullOrWhiteSpace(src.Email)) dst.Email = src.Email;
                if (!string.IsNullOrWhiteSpace(src.Inn)) dst.Inn = src.Inn;
                if (!string.IsNullOrWhiteSpace(src.Kpp)) dst.Kpp = src.Kpp;
                if (!string.IsNullOrWhiteSpace(src.LogoBase64)) dst.LogoBase64 = src.LogoBase64;
            }
        }

        /// <summary>
        /// Рендер шаблона и показ окна предпросмотра.
        /// В движок передаём непосредственно модель; TemplateEngine сам кладёт её в <c>data</c>
        /// и добавляет <c>brand</c> + фильтры форматирования.
        /// </summary>
        public static async Task ShowTemplateAsync(IWin32Window owner, string templateName, string title, object? model)
        {
            // оставляем контекст UI-потока
            var html = await Engine.RenderAsync(templateName, model, title);
            var wndTitle = string.IsNullOrWhiteSpace(title)
                ? (Engine.Brand.AppTitle ?? "Отчёт")
                : title;

            await HtmlPreviewForm.ShowAsync(owner, wndTitle, html);
        }

        // ====== Удобные фасады под конкретные формы ======

        public static async Task ShowWorkOrderA4Async(IWin32Window owner, SessionContext session, Guid woId)
        {
            var vm = await ReportQueries.GetWorkOrder(session, woId);
            await ShowTemplateAsync(owner, "WO_A4", "Заказ-наряд (A4)", vm);
        }

        public static async Task ShowInvoiceA4Async(IWin32Window owner, SessionContext session, Guid invId)
        {
            var vm = await ReportQueries.GetCustomerInvoice(session, invId);
            await ShowTemplateAsync(owner, "Invoice_A4", "Счёт (A4)", vm);
        }

        public static async Task ShowInvoice80mmAsync(IWin32Window owner, SessionContext session, Guid invId)
        {
            var vm = await ReportQueries.GetCustomerInvoice(session, invId);
            await ShowTemplateAsync(owner, "Invoice_80mm", "Квитанция (80 мм)", vm);
        }

        public static async Task ShowWOGoodsIssueAsync(IWin32Window owner, SessionContext session, Guid woId)
        {
            var vm = await ReportQueries.GetWOGoodsIssue(session, woId);
            await ShowTemplateAsync(owner, "WOGoodsIssue_A4", "Списание по наряду (A4)", vm);
        }
    }
}
