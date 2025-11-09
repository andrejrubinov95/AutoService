using System.Data;
using Dapper;
using Npgsql;

namespace Autoservice.Tests
{
    public static class Db
    {
        public static async Task<T> WithAdmin<T>(Func<IDbConnection, Task<T>> action)
        {
            await using var con = new NpgsqlConnection(DatabaseFixture.AdminCstr);
            await con.OpenAsync();
            return await action(con);
        }
        public static async Task WithAdmin(Func<IDbConnection, Task> action)
            => await WithAdmin<object>(async c => { await action(c); return 0; });

        public static async Task<T> WithApp<T>(Func<IDbConnection, Task<T>> action)
        {
            await using var con = new NpgsqlConnection(DatabaseFixture.AppCstr);
            await con.OpenAsync();
            return await action(con);
        }
        public static async Task WithApp(Func<IDbConnection, Task> action)
            => await WithApp<object>(async c => { await action(c); return 0; });
    }
}