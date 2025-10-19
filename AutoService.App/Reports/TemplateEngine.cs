using Scriban;
using Scriban.Runtime;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;

namespace AutoService.App.Reports
{
    public sealed class TemplateEngine
    {
        public BrandInfo Brand { get; } = new BrandInfo();

        // name: "Hello" -> ресурс "AutoService.App.Reports.Templates.Hello.sbnhtml"
        public async Task<string> RenderAsync(string name, object? model, string? title)
        {
            var asm = Assembly.GetExecutingAssembly();
            var resName = $"AutoService.App.Reports.Templates.{name}.sbnhtml";

            using var stream = asm.GetManifestResourceStream(resName)
                ?? throw new FileNotFoundException($"Шаблон не найден в ресурсах: {resName}");
            using var reader = new StreamReader(stream);
            var text = await reader.ReadToEndAsync().ConfigureAwait(false);

            var tpl = Template.Parse(text, resName);
            if (tpl.HasErrors)
                throw new System.Exception(string.Join("\n", tpl.Messages));

            var ctx = new TemplateContext();
            var globals = new ScriptObject();

            // Глобальные переменные
            globals.SetValue("brand", Brand, true);
            globals.SetValue("title", title ?? string.Empty, true);
            globals.SetValue("data", model ?? new object(), true);  // ВСЕГДА есть data

            ctx.PushGlobal(globals);
            return await tpl.RenderAsync(ctx).ConfigureAwait(false);
        }

        public sealed class BrandInfo
        {
            public string AppTitle { get; set; } = "AutoService";
            public string? OrgName { get; set; }
            public string? Address { get; set; }
            public string? Phone { get; set; }
            public string? Email { get; set; }
            public string? Inn { get; set; }
            public string? Kpp { get; set; }
            public string? LogoBase64 { get; set; }
        }
    }
}
