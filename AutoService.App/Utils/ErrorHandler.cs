using System;
using System.Data.Common;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Npgsql;

namespace AutoService.App.Utils
{
    /// <summary>
    /// Единая обработка ошибок UI: человекочитаемые сообщения для Postgres/Dapper/общих исключений.
    /// </summary>
    public static class ErrorHandler
    {
        /// <summary>
        /// Универсальный "try/catch" для async-обработчиков кнопок.
        /// Пример: await ErrorHandler.RunUiSafe(async () => { ... }, "Наряд", this);
        /// </summary>
        public static async Task RunUiSafe(Func<Task> action, string title, IWin32Window? owner = null)
        {
            try
            {
                await action().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Show(ex, title, owner);
            }
        }

        /// <summary>
        /// Показать дружелюбное сообщение об ошибке.
        /// </summary>
        public static void Show(Exception ex, string title, IWin32Window? owner = null)
        {
            var e = Unwrap(ex);
            string msg;

            switch (e)
            {
                case PostgresException pg:
                    msg = FormatPg(pg);
                    break;

                case DbException dbex:
                    msg = FormatDb(dbex);
                    break;

                default:
                    msg = FormatGeneric(e);
                    break;
            }

            Debug.WriteLine($"[Error] {title}: {msg}\n{e}");
            MessageBox.Show(owner, msg, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        // ---------- helpers ----------

        private static Exception Unwrap(Exception ex)
        {
            // Dapper часто заворачивает в TargetInvocationException/InvalidOperationException/AggregateException
            while (ex is TargetInvocationException tie && tie.InnerException != null) ex = tie.InnerException;
            if (ex is AggregateException ae && ae.InnerExceptions.Count == 1) ex = ae.InnerExceptions[0];
            return ex;
        }

        private static string FormatDb(DbException ex)
        {
            // Базовая ветка для провайдеров ADO.NET (если это не Npgsql/PostgresException)
            return $"{ex.Message}";
        }

        private static string FormatGeneric(Exception ex)
        {
            // Короткий и понятный текст, без стека
            return ex.Message;
        }

        private static string FormatPg(PostgresException pg)
        {
            // Часто встречающиеся SQLSTATE -> дружелюбные сообщения
            // https://www.postgresql.org/docs/current/errcodes-appendix.html
            string friendly;

            switch (pg.SqlState)
            {
                case PostgresErrorCodes.UniqueViolation:           // 23505
                    friendly = "Нарушение уникальности. Такая запись уже существует.";
                    break;
                case PostgresErrorCodes.ForeignKeyViolation:       // 23503
                    friendly = "Нарушение ссылочной целостности. Есть связанные записи — операция запрещена.";
                    break;
                case PostgresErrorCodes.NotNullViolation:          // 23502
                    friendly = "Обязательное поле не заполнено.";
                    break;
                case PostgresErrorCodes.CheckViolation:            // 23514
                    friendly = "Нарушено ограничение CHECK. Проверьте значения полей.";
                    break;
                case PostgresErrorCodes.InsufficientPrivilege:     // 42501
                    friendly = "Недостаточно прав для выполнения операции.";
                    break;
                case PostgresErrorCodes.InvalidTextRepresentation: // 22P02
                    friendly = "Некорректный формат данных (например, GUID, дата или число).";
                    break;
                case PostgresErrorCodes.UndefinedFunction:         // 42883
                    friendly = "Требуемая функция БД не найдена. Проверьте, что скрипты БД применены.";
                    break;
                case PostgresErrorCodes.UndefinedTable:            // 42P01
                    friendly = "Требуемая таблица/представление не найдено. Обновите схему БД.";
                    break;
                default:
                    // По умолчанию покажем текст сервера БД
                    friendly = pg.MessageText;
                    break;
            }

            // Дополняем деталями, если они есть (кратко, без "шумных" полей)
            string extra =
                JoinNonEmpty(
                    label: "",
                    pg.Detail,
                    pg.Hint,
                    (!string.IsNullOrWhiteSpace(pg.ConstraintName) ? $"Ограничение: {pg.ConstraintName}" : null),
                    (!string.IsNullOrWhiteSpace(pg.ColumnName)     ? $"Поле: {pg.ColumnName}" : null),
                    (!string.IsNullOrWhiteSpace(pg.TableName)      ? $"Таблица: {pg.TableName}" : null)
                );

            var suffix = string.IsNullOrWhiteSpace(extra) ? "" : "\n\n" + extra;
            return $"{friendly}{suffix}";
        }

        private static string JoinNonEmpty(string label, params string?[] parts)
        {
            var buf = new System.Text.StringBuilder();
            foreach (var p in parts)
            {
                if (!string.IsNullOrWhiteSpace(p))
                {
                    if (buf.Length > 0) buf.AppendLine();
                    buf.Append(p!.Trim());
                }
            }
            return buf.ToString();
        }
    }
}
