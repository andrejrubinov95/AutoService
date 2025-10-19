using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Npgsql;

namespace AutoService.Data
{
    public interface IAuthRepository
    {
        /// <summary>
        /// Пробует открыть соединение с указанными логином/паролем.
        /// Возвращает true при успешном подключении.
        /// </summary>
        Task<(bool Ok, string? Error)> TryLoginAsync(string username, string password, CancellationToken ct = default);

        /// <summary>
        /// Информация о текущем пользователе и соединении (через текущее подключение приложения).
        /// </summary>
        Task<CurrentUserInfo> GetCurrentUserAsync(CancellationToken ct = default);

        /// <summary>
        /// Роли PostgreSQL, членом которых является текущий пользователь (с учётом наследования).
        /// </summary>
        Task<IReadOnlyList<string>> GetRolesAsync(CancellationToken ct = default);
    }

    public sealed class AuthRepository : IAuthRepository
    {
        private readonly IDbConnectionFactory _factory;

        public AuthRepository(IDbConnectionFactory factory) => _factory = factory;

        public async Task<(bool Ok, string? Error)> TryLoginAsync(string username, string password, CancellationToken ct = default)
        {
            // Берём базовую строку подключения из фабрики и подменяем только логин/пароль
            var baseCs = _factory.BuildConnectionString();
            var csb = new NpgsqlConnectionStringBuilder(baseCs)
            {
                Username = username,
                Password = password
            };

            await using var conn = new NpgsqlConnection(csb.ConnectionString);
            try
            {
                await conn.OpenAsync(ct).ConfigureAwait(false);
                // Успех — сразу закрываем
                await conn.CloseAsync().ConfigureAwait(false);
                return (true, null);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public async Task<CurrentUserInfo> GetCurrentUserAsync(CancellationToken ct = default)
        {
            await using var conn = (System.Data.Common.DbConnection)await _factory.CreateOpenAsync(ct).ConfigureAwait(false);

            const string sql = @"
select current_user        as CurrentUser,
       session_user        as SessionUser,
       inet_client_addr()  as ClientAddr,
       inet_server_addr()  as ServerAddr,
       inet_client_port()  as ClientPort,
       inet_server_port()  as ServerPort,
       version()           as PgVersion
";

            var row = await conn.QuerySingleAsync<dynamic>(new CommandDefinition(sql, cancellationToken: ct)).ConfigureAwait(false);

            return new CurrentUserInfo
            {
                CurrentUser = row.currentuser,
                SessionUser = row.sessionuser,
                ClientAddr  = row.clientaddr?.ToString(),
                ServerAddr  = row.serveraddr?.ToString(),
                ClientPort  = (int?)row.clientport,
                ServerPort  = (int?)row.serverport,
                PgVersion   = row.pgversion
            };
        }

        public async Task<IReadOnlyList<string>> GetRolesAsync(CancellationToken ct = default)
        {
            await using var conn = (System.Data.Common.DbConnection)await _factory.CreateOpenAsync(ct).ConfigureAwait(false);

            // Все роли, членство в которых есть у current_user (включая унаследованные)
            const string sql = @"
select r.rolname
from pg_roles r
where pg_has_role(current_user, r.oid, 'member')
order by r.rolname;
";
            var roles = await conn.QueryAsync<string>(new CommandDefinition(sql, cancellationToken: ct)).ConfigureAwait(false);
            return roles.AsList();
        }
    }

    public sealed class CurrentUserInfo
    {
        public string? CurrentUser { get; init; }
        public string? SessionUser { get; init; }
        public string? ClientAddr  { get; init; }
        public string? ServerAddr  { get; init; }
        public int?    ClientPort  { get; init; }
        public int?    ServerPort  { get; init; }
        public string? PgVersion   { get; init; }
    }
}
