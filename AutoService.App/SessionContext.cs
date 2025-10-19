using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoService.Data;
using Npgsql;

namespace AutoService.App
{
    /// <summary>
    /// Глобальный контекст сессии приложения: строка подключения, текущий пользователь и его роли.
    /// Предоставляет доступ к общим репозиториям (SqlRunner/AuthRepository).
    /// </summary>
    public sealed class SessionContext
    {
        private readonly object _sync = new();
        private IDbConnectionFactory _factory = null!;
        private ISqlRunner _sql = null!;
        private IAuthRepository _auth = null!;
        private string _connectionString = "";
        private string _userLabel = "";

        private readonly HashSet<string> _roles = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Имя текущего пользователя (current_user в PostgreSQL).</summary>
        public string CurrentUser { get; private set; } = "";

        /// <summary>Человекочитаемая подпись подключения: user@host:port/db.</summary>
        public string UserLabel => _userLabel;

        /// <summary>Текущие роли PostgreSQL (включая унаследованные).</summary>
        public IReadOnlyCollection<string> Roles
        {
            get { lock (_sync) return _roles.ToArray(); }
        }

        /// <summary>Универсальный исполнитель SQL/Stored Procedures (Dapper).</summary>
        public ISqlRunner Sql => _sql;

        /// <summary>Репозиторий авторизации/ролей.</summary>
        public IAuthRepository Auth => _auth;

        /// <summary>Событие вызывается при изменении набора ролей.</summary>
        public event EventHandler? RolesChanged;

        /// <summary>
        /// Инициализирует контекст: создаёт фабрику/репозитории и подгружает текущего пользователя и его роли.
        /// </summary>
        public async Task InitializeAsync(string connectionString, string userLabel, CancellationToken ct = default)
        {
            SetConnectionString(connectionString, userLabel);
            await RefreshIdentityAsync(ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Меняет строку подключения и пересоздаёт фабрику/репозитории (без запроса ролей).
        /// </summary>
        public void SetConnectionString(string connectionString, string userLabel)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new ArgumentException("Connection string is empty.", nameof(connectionString));
            _factory = new DirectConnFactory(_connectionString);
            lock (_sync)
            {
                _connectionString = connectionString;
                _userLabel = userLabel;

                // Фабрика открывает новое соединение при каждом вызове.
                _factory = new DirectConnFactory(_connectionString);

                // ВАЖНО: SqlRunner создаём от фабрики, а не от одного NpgsqlConnection!
                // Это убирает гонки и ошибку "A command is already in progress".
                _sql = new SqlRunner(new NpgsqlConnection(_connectionString));

                _auth = new AuthRepository(_factory);
            }
        }

        /// <summary>
        /// Обновляет текущего пользователя и список ролей из БД.
        /// </summary>
        public async Task RefreshRolesAsync(CancellationToken ct = default)
        {
            await RefreshIdentityAsync(ct).ConfigureAwait(false);
        }

        private async Task RefreshIdentityAsync(CancellationToken ct)
        {
            var me = await _auth.GetCurrentUserAsync(ct).ConfigureAwait(false);
            var roles = await _auth.GetRolesAsync(ct).ConfigureAwait(false);

            bool changed = false;
            lock (_sync)
            {
                CurrentUser = me.CurrentUser ?? "";
                changed = SyncRoles(roles);
            }

            if (changed) RolesChanged?.Invoke(this, EventArgs.Empty);
        }

        private bool SyncRoles(IReadOnlyList<string> newRoles)
        {
            bool changed = false;

            // Удалить отсутствующие
            var toRemove = new List<string>();
            foreach (var r in _roles)
                if (!newRoles.Contains(r, StringComparer.OrdinalIgnoreCase))
                    toRemove.Add(r);
            foreach (var r in toRemove)
            {
                _roles.Remove(r);
                changed = true;
            }

            // Добавить новые
            foreach (var r in newRoles)
            {
                if (_roles.Add(r)) changed = true;
            }

            return changed;
        }

        // Вспомогательная фабрика на основе готовой connection string
        private sealed class DirectConnFactory : IDbConnectionFactory
        {
            private readonly string _cs;
            public DirectConnFactory(string cs) => _cs = cs;

            public System.Data.IDbConnection Create() => new NpgsqlConnection(_cs);

            public async Task<System.Data.IDbConnection> CreateOpenAsync(CancellationToken ct = default)
            {
                var conn = new NpgsqlConnection(_cs);
                await conn.OpenAsync(ct).ConfigureAwait(false);
                return conn;
            }

            public string BuildConnectionString() => _cs;
        }
    }

    internal static class RoleExtensions
    {
        public static bool HasAnyRole(this IReadOnlyCollection<string> roles, params string[] candidates)
        {
            foreach (var c in candidates)
                foreach (var r in roles)
                    if (string.Equals(r, c, StringComparison.OrdinalIgnoreCase))
                        return true;
            return false;
        }
    }
}
