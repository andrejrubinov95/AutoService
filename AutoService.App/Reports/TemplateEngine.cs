using Scriban;
using Scriban.Runtime;
using Scriban.Parsing;
using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Text;

namespace AutoService.App.Reports
{
    /// <summary>Рендерер Scriban-шаблонов, общие фильтры/утилиты и поддержка include.</summary>
    public sealed class TemplateEngine
    {
        private readonly CultureInfo _ru = new("ru-RU");
        private bool _brandLoadedOnce;

        /// <summary>Текущий бренд (можно переопределить в Program.cs через ReportApi.Brand).</summary>
        public BrandInfo Brand { get; } = new();

        /// <summary>
        /// Рендер встроенного шаблона по имени: "Invoice_A4" → "AutoService.App.Reports.Templates.Invoice_A4.sbnhtml".
        /// В шаблон прокидываются:
        ///   brand – реквизиты организации,
        ///   title – заголовок окна,
        ///   data  – модель отчёта (ВСЕГДА есть, даже если null),
        /// А также функции/фильтры: include, n, n2, money, qty, dmy, datetime, date.
        /// </summary>
        public async Task<string> RenderAsync(string name, object? model, string? title)
        {
            EnsureBrandLoaded();

            var asm = Assembly.GetExecutingAssembly();
            var resName = $"AutoService.App.Reports.Templates.{name}.sbnhtml";

            using var stream = asm.GetManifestResourceStream(resName)
                ?? throw new FileNotFoundException($"Шаблон не найден в ресурсах: {resName}");
            using var reader = new StreamReader(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), detectEncodingFromByteOrderMarks: true);
            var text = await reader.ReadToEndAsync().ConfigureAwait(false);


            var template = Template.Parse(text, resName);
            if (template.HasErrors)
                throw new Exception(string.Join("\n", template.Messages));

            // Контекст с загрузчиком include (для {{ include 'Styles/print.css' }} и {% include %})
            var ctx = new TemplateContext
            {
                TemplateLoader = new ReportsTemplateLoader()
            };

            // --- Глобалы ---
            var globals = new ScriptObject();
            globals.SetValue("brand", Brand, true);
            globals.SetValue("title", title ?? string.Empty, true);
            globals.SetValue("data", model ?? new object(), true); // ВСЕГДА есть data

            // === Фильтры/функции ===
            // Делегаты регистрируем напрямую в globals.Import("имя", делегат),
            // используя сигнатуры с TemplateContext первым параметром — Scriban корректно распознаёт их как цели пайпа.
            globals.Import("include", new Func<TemplateContext, string, string>((context, relativePath) =>
            {
                if (string.IsNullOrWhiteSpace(relativePath)) return string.Empty;
                if (context.TemplateLoader is ReportsTemplateLoader loader)
                {
                    return loader.TryLoadFromDiskOnly(relativePath)
                        ?? loader.TryLoadFromResourceOnly(relativePath)
                        ?? string.Empty;
                }
                return string.Empty;
            }));

            // Числа
            globals.Import("n", new Func<TemplateContext, object?, string, string>((_, v, fmt)
                => FormatNumber(v, string.IsNullOrWhiteSpace(fmt) ? "G" : fmt)));
            globals.Import("n2", new Func<TemplateContext, object?, string>((_, v)
                => FormatNumber(v, "N2")));
            globals.Import("money", new Func<TemplateContext, object?, string>((_, v)
                => FormatNumber(v, "N2")));
            globals.Import("qty", new Func<TemplateContext, object?, string>((_, v)
                => FormatNumber(v, "N2")));

            // Даты
            globals.Import("dmy", new Func<TemplateContext, object?, string>((_, v)
                => FormatDate(v, withTime: false)));
            globals.Import("datetime", new Func<TemplateContext, object?, string>((_, v)
                => FormatDate(v, withTime: true)));

            // Для совместимости: позволим писать и | date (переопределим builtin-модуль date одноимённой функцией-форматтером)
            globals.Import("date", new Func<TemplateContext, object?, string>((_, v)
                => FormatDate(v, withTime: false)));

            ctx.PushGlobal(globals);

            return await template.RenderAsync(ctx).ConfigureAwait(false);
        }

        // ============================= Helpers =============================

        private string FormatNumber(object? v, string format)
        {
            if (v is null || v is DBNull) return string.Empty;
            try
            {
                var dec = Convert.ToDecimal(v, _ru);
                return dec.ToString(format, _ru);
            }
            catch
            {
                return Convert.ToString(v, _ru) ?? string.Empty;
            }
        }

        private string FormatDate(object? v, bool withTime)
        {
            if (v is null || v is DBNull) return string.Empty;
            try
            {
                var dt = Convert.ToDateTime(v, _ru);
                return withTime ? dt.ToString("dd.MM.yyyy HH:mm", _ru) : dt.ToString("dd.MM.yyyy", _ru);
            }
            catch
            {
                return Convert.ToString(v, _ru) ?? string.Empty;
            }
        }

        /// <summary>Ленивая загрузка бренда из Reports/_Brand.json (файл рядом с exe) либо из embedded-ресурса.</summary>
        private void EnsureBrandLoaded()
        {
            if (_brandLoadedOnce) return;
            _brandLoadedOnce = true;

            try
            {
                BrandInfo? fromJson = null;

                var baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var filePath = Path.Combine(baseDir, "Reports", "_Brand.json");

                if (File.Exists(filePath))
                {
                    var json = File.ReadAllText(filePath);
                    fromJson = JsonSerializer.Deserialize<BrandInfo>(json, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                }
                else
                {
                    var asm = Assembly.GetExecutingAssembly();
                    const string resName = "AutoService.App.Reports._Brand.json";
                    using var rs = asm.GetManifestResourceStream(resName);
                    if (rs != null)
                    {
                        using var sr = new StreamReader(rs);
                        var json = sr.ReadToEnd();
                        fromJson = JsonSerializer.Deserialize<BrandInfo>(json, new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });
                    }
                }

                if (fromJson != null)
                    CopyBrand(fromJson, Brand);
            }
            catch
            {
                // Игнорируем — в отчётах просто будут пустые/дефолтные поля бренда.
            }
        }

        private static void CopyBrand(BrandInfo src, BrandInfo dst)
        {
            if (!string.IsNullOrWhiteSpace(src.AppTitle)) dst.AppTitle = src.AppTitle;
            if (!string.IsNullOrWhiteSpace(src.OrgName)) dst.OrgName = src.OrgName;
            if (!string.IsNullOrWhiteSpace(src.Address)) dst.Address = src.Address;
            if (!string.IsNullOrWhiteSpace(src.Phone)) dst.Phone = src.Phone;
            if (!string.IsNullOrWhiteSpace(src.Email)) dst.Email = src.Email;
            if (!string.IsNullOrWhiteSpace(src.Inn)) dst.Inn = src.Inn;
            if (!string.IsNullOrWhiteSpace(src.Kpp)) dst.Kpp = src.Kpp;
            if (!string.IsNullOrWhiteSpace(src.LogoBase64)) dst.LogoBase64 = src.LogoBase64;
        }

        /// <summary>ITemplateLoader для {% include %} и функции include('...'). Ищет сперва в ./Reports, затем в embedded-ресурсах.</summary>
        private sealed class ReportsTemplateLoader : ITemplateLoader
        {
            private readonly string _reportsDir = Path.Combine(AppContext.BaseDirectory, "Reports");

            public string GetPath(TemplateContext context, SourceSpan callerSpan, string templatePath)
                => templatePath.Replace('\\', '/');

            public string Load(TemplateContext context, SourceSpan callerSpan, string templatePath)
                => TryLoadFromDiskOnly(templatePath)
                   ?? TryLoadFromResourceOnly(templatePath)
                   ?? throw new FileNotFoundException($"Include not found: {templatePath}");

            public ValueTask<string> LoadAsync(TemplateContext context, SourceSpan callerSpan, string templatePath)
                => new(Load(context, callerSpan, templatePath));

            // ==== NEW: robust reading with encoding auto-detect (UTF-8 -> CP1251 fallback) ====

            public string? TryLoadFromDiskOnly(string templatePath)
            {
                var p1 = Path.Combine(_reportsDir, templatePath.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(p1)) return null;
                var bytes = File.ReadAllBytes(p1);
                return DecodeText(bytes);
            }

            public string? TryLoadFromResourceOnly(string templatePath)
            {
                var asm = Assembly.GetExecutingAssembly();
                var resName = $"AutoService.App.Reports.{templatePath.Replace('/', '.')}";
                using var s = asm.GetManifestResourceStream(resName);
                if (s == null) return null;
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                return DecodeText(ms.ToArray());
            }

            private static string DecodeText(byte[] bytes)
            {
                // 1) Пытаемся как строгий UTF-8
                try
                {
                    var utf8Strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
                    return utf8Strict.GetString(bytes);
                }
                catch (DecoderFallbackException)
                {
                    // 2) Фоллбек на Windows-1251 (частый кейс для русских файлов)
                    try
                    {
                        var cp1251 = Encoding.GetEncoding(1251);
                        return cp1251.GetString(bytes);
                    }
                    catch
                    {
                        // 3) как есть (мягкий UTF-8), чтобы не падать
                        return Encoding.UTF8.GetString(bytes);
                    }
                }
            }
        }

        // ============================= DTO =============================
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
