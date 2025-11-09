// AutoService.App/Utils/PrintPrefs.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace AutoService.App.Utils
{
    /// <summary>
    /// Локальные пользовательские настройки печати:
    /// для каждой формы запоминаем последний выбранный шаблон.
    /// Схема файла поддерживает два формата:
    /// 1) Корень = объект PrintPrefs (простой вариант).
    /// 2) Корень = общий JSON, где есть секция "PrintPrefs": { ... } (совместимо с appsettings.user.json).
    /// </summary>
    public sealed class PrintPrefs
    {
        private static readonly object _sync = new();
        private static readonly JsonSerializerOptions _json = new() { WriteIndented = true };

        /// <summary>formKey -> templateName (например: "CustomerInvoiceForm" → "Invoice_A4").</summary>
        public Dictionary<string, string> LastTemplateByForm { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Путь к локальному файлу настроек (рядом с exe).</summary>
        public static string FilePath => Path.Combine(AppContext.BaseDirectory, "appsettings.user.json");

        private const string SectionName = "PrintPrefs";

        // ---------- API ----------

        public static PrintPrefs Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return new PrintPrefs();

                var json = File.ReadAllText(FilePath, new UTF8Encoding(false));
                if (string.IsNullOrWhiteSpace(json)) return new PrintPrefs();

                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    return new PrintPrefs();

                // Попробуем секцию "PrintPrefs"
                if (doc.RootElement.TryGetProperty(SectionName, out var sec) &&
                    sec.ValueKind == JsonValueKind.Object)
                {
                    var prefs = sec.Deserialize<PrintPrefs>(_json);
                    return prefs ?? new PrintPrefs();
                }

                // Иначе — попробуем весь корень как PrintPrefs
                var direct = JsonSerializer.Deserialize<PrintPrefs>(json, _json);
                return direct ?? new PrintPrefs();
            }
            catch
            {
                return new PrintPrefs(); // на любую ошибку — дефолт
            }
        }

        public void Save()
        {
            try
            {
                lock (_sync)
                {
                    // создадим папку при необходимости
                    var dir = Path.GetDirectoryName(FilePath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    string resultJson;

                    if (File.Exists(FilePath))
                    {
                        var original = File.ReadAllText(FilePath, new UTF8Encoding(false));
                        try
                        {
                            using var doc = JsonDocument.Parse(original);
                            if (doc.RootElement.ValueKind == JsonValueKind.Object)
                            {
                                // Перепишем/добавим секцию "PrintPrefs", остальные свойства сохраним
                                using var ms = new MemoryStream();
                                using (var writer = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
                                {
                                    writer.WriteStartObject();

                                    foreach (var p in doc.RootElement.EnumerateObject())
                                    {
                                        if (p.NameEquals(SectionName)) continue; // заменим
                                        p.WriteTo(writer);
                                    }

                                    writer.WritePropertyName(SectionName);
                                    JsonSerializer.Serialize(writer, this, _json);

                                    writer.WriteEndObject();
                                }
                                resultJson = Encoding.UTF8.GetString(ms.ToArray());
                            }
                            else
                            {
                                // Корень не-объект — сохраним просто prefs
                                resultJson = JsonSerializer.Serialize(this, _json);
                            }
                        }
                        catch
                        {
                            // Файл битый — перезапишем prefs
                            resultJson = JsonSerializer.Serialize(this, _json);
                        }
                    }
                    else
                    {
                        // файла ещё нет — пишем только prefs
                        resultJson = JsonSerializer.Serialize(this, _json);
                    }

                    // Атомичная запись
                    var tmp = Path.GetTempFileName();
                    File.WriteAllText(tmp, resultJson, new UTF8Encoding(false));
#if NET6_0_OR_GREATER
                    File.Move(tmp, FilePath, true);
#else
                    if (File.Exists(FilePath)) File.Delete(FilePath);
                    File.Move(tmp, FilePath);
#endif
                }
            }
            catch
            {
                // Тихо игнорируем — не критично
            }
        }

        public string? GetLast(string formKey)
            => string.IsNullOrWhiteSpace(formKey)
               ? null
               : (LastTemplateByForm.TryGetValue(formKey, out var t) ? t : null);

        public void SetLast(string formKey, string templateName)
        {
            if (string.IsNullOrWhiteSpace(formKey) || string.IsNullOrWhiteSpace(templateName))
                return;

            LastTemplateByForm[formKey] = templateName;
            Save();
        }
    }
}
