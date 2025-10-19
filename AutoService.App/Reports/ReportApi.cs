using System.Threading.Tasks;
using System.Windows.Forms;

namespace AutoService.App.Reports
{
    /// <summary>Публичный API печати/просмотра отчётов.</summary>
    public static class ReportApi
    {
        private static TemplateEngine? _engine;
        internal static TemplateEngine Engine => _engine ??= new TemplateEngine();

        private static BrandInfo _brand = new();

        /// <summary>
        /// Реквизиты организации, доступно для присвоения в Program.cs:
        /// <code>
        /// ReportApi.Brand = new BrandInfo { AppTitle = "...", OrgName = "...", Inn = "...", Kpp = "..." };
        /// </code>
        /// В шаблонах — как <c>brand.*</c> (например, <c>{{ brand.app_title }}</c>).
        /// </summary>
        public static BrandInfo Brand
        {
            get => _brand;
            set => _brand = value ?? new BrandInfo();
        }

        /// <summary>
        /// Рендер шаблона и показ окна предпросмотра.
        /// В шаблон передаётся:
        ///  - <c>data</c>  → ваш модельный объект
        ///  - <c>brand</c> → реквизиты организации
        /// </summary>
        public static async Task ShowTemplateAsync(
            IWin32Window owner,
            string templateName,
            string title,
            object? model)
        {
            var payload = new { data = model, brand = _brand };
            var html = await Engine.RenderAsync(templateName, payload, title).ConfigureAwait(false);
            await HtmlPreviewForm.ShowAsync(owner, title ?? "Отчёт", html);
        }
    }

    /// <summary>DTO с реквизитами бренда/организации. Имена свойств мэпятся в snake_case в Scriban.</summary>
    public sealed class BrandInfo
    {
        public string? AppTitle { get; set; }
        public string? OrgName { get; set; }
        public string? Address { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? Inn { get; set; }
        public string? Kpp { get; set; }
        public string? LogoBase64 { get; set; }
    }
}
