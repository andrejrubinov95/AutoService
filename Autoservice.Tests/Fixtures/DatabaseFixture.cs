using System;
using System.IO;
using System.Threading.Tasks;
using Dapper;
using Npgsql;
using NUnit.Framework;

[assembly: Parallelizable(ParallelScope.None)] // одна БД — без параллельного прогона

namespace Autoservice.Tests
{
    [SetUpFixture]
    public class DatabaseFixture
    {
        internal static string AdminCstr =>
            Environment.GetEnvironmentVariable("TEST_DB_CONNSTRING_ADMIN")
            ?? throw new InvalidOperationException("Set TEST_DB_CONNSTRING_ADMIN");

        internal static string AppCstr =>
            Environment.GetEnvironmentVariable("TEST_DB_CONNSTRING_UMARIA")
            ?? throw new InvalidOperationException("Set TEST_DB_CONNSTRING_UMARIA");

        [OneTimeSetUp]
        public async Task OneTimeSetUp()
        {
            // однократный сид (можно оставить пустым, если уже накатили руками)
            var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Sql", "Seed_Minimal.sql");
            if (File.Exists(path))
            {
                var seed = await File.ReadAllTextAsync(path);
                await using var con = new NpgsqlConnection(AdminCstr);
                await con.OpenAsync();
                if (!string.IsNullOrWhiteSpace(seed))
                    await con.ExecuteAsync(seed);
            }
        }

        // Никаких [TearDown] здесь! Если нужно – используйте OneTimeTearDown.
        [OneTimeTearDown]
        public async Task OneTimeTearDown()
        {
            await Task.CompletedTask;
        }
    }
}
