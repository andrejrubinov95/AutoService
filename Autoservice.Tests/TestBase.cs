using System.IO;
using System.Threading.Tasks;
using Dapper;
using Npgsql;
using NUnit.Framework;

namespace Autoservice.Tests
{
    /// <summary>
    /// Базовый класс: после КАЖДОГО теста делает мягкий сброс данных.
    /// Наследуйте от него все ваши тестовые классы.
    /// </summary>
    public abstract class TestBase
    {
        [TearDown]
        public async Task ResetAfterEachTest()
        {
            var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Sql", "Reset_Soft.sql");
            if (!File.Exists(path)) return;

            var reset = await File.ReadAllTextAsync(path);
            await using var con = new NpgsqlConnection(DatabaseFixture.AdminCstr);
            await con.OpenAsync();
            if (!string.IsNullOrWhiteSpace(reset))
                await con.ExecuteAsync(reset);
        }
    }
}
