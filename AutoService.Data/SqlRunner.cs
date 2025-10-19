using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Npgsql;

namespace AutoService.Data
{
    public interface ISqlRunner
    {
        Task<IEnumerable<T>> QueryAsync<T>(string sql, object? args = null,
            CommandType? commandType = null, CancellationToken ct = default, NpgsqlTransaction? tx = null);

        Task<T> QuerySingleAsync<T>(string sql, object? args = null,
            CommandType? commandType = null, CancellationToken ct = default, NpgsqlTransaction? tx = null);

        Task<T?> QuerySingleOrDefaultAsync<T>(string sql, object? args = null,
            CommandType? commandType = null, CancellationToken ct = default, NpgsqlTransaction? tx = null);

        Task<int> ExecuteAsync(string sql, object? args = null,
            CommandType? commandType = null, CancellationToken ct = default, NpgsqlTransaction? tx = null);

        Task<int> ExecuteProcAsync(string procName, object? args = null,
            CancellationToken ct = default, NpgsqlTransaction? tx = null);

        Task<TResult> WithTransactionAsync<TResult>(Func<NpgsqlTransaction, Task<TResult>> action,
            IsolationLevel isolation = IsolationLevel.ReadCommitted, CancellationToken ct = default);

        Task WithTransactionAsync(Func<NpgsqlTransaction, Task> action,
            IsolationLevel isolation = IsolationLevel.ReadCommitted, CancellationToken ct = default);

        NpgsqlConnection Connection { get; }
    }

    /// <summary>
    /// Обёртка над Npgsql + Dapper с сериализацией команд на одном соединении.
    /// </summary>
    public sealed class SqlRunner : ISqlRunner
    {
        // Один SqlRunner = одно подключение.
        public NpgsqlConnection Connection { get; }

        // Семафор сериализует параллельные команды на одном соединении.
        private readonly SemaphoreSlim _gate = new(1, 1);

        // Флажок "мы уже внутри транзакции этого SqlRunner" → разрешает реентерабельность.
        private static readonly AsyncLocal<bool> _inTxn = new();

        public SqlRunner(NpgsqlConnection connection)
        {
            Connection = connection ?? throw new ArgumentNullException(nameof(connection));
        }

        private async Task EnsureOpenAsync(CancellationToken ct)
        {
            if (Connection.State != ConnectionState.Open)
                await Connection.OpenAsync(ct).ConfigureAwait(false);
        }

        // Универсальные помощники с реентерабельной блокировкой.
        private async Task<T> WithLock<T>(Func<Task<T>> body, bool alreadyLocked, CancellationToken ct)
        {
            if (alreadyLocked)
                return await body().ConfigureAwait(false);

            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try { return await body().ConfigureAwait(false); }
            finally { _gate.Release(); }
        }

        private async Task WithLock(Func<Task> body, bool alreadyLocked, CancellationToken ct)
        {
            if (alreadyLocked)
            {
                await body().ConfigureAwait(false);
                return;
            }

            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try { await body().ConfigureAwait(false); }
            finally { _gate.Release(); }
        }

        public Task<IEnumerable<T>> QueryAsync<T>(string sql, object? args = null,
            CommandType? commandType = null, CancellationToken ct = default, NpgsqlTransaction? tx = null)
        {
            bool locked = _inTxn.Value || tx != null;
            return WithLock(async () =>
            {
                await EnsureOpenAsync(ct).ConfigureAwait(false);
                var def = new CommandDefinition(sql, args, transaction: tx, commandType: commandType, cancellationToken: ct);
                return await Connection.QueryAsync<T>(def).ConfigureAwait(false);
            }, locked, ct);
        }

        public Task<T> QuerySingleAsync<T>(string sql, object? args = null,
            CommandType? commandType = null, CancellationToken ct = default, NpgsqlTransaction? tx = null)
        {
            bool locked = _inTxn.Value || tx != null;
            return WithLock(async () =>
            {
                await EnsureOpenAsync(ct).ConfigureAwait(false);
                var def = new CommandDefinition(sql, args, transaction: tx, commandType: commandType, cancellationToken: ct);
                return await Connection.QuerySingleAsync<T>(def).ConfigureAwait(false);
            }, locked, ct);
        }

        public Task<T?> QuerySingleOrDefaultAsync<T>(string sql, object? args = null,
            CommandType? commandType = null, CancellationToken ct = default, NpgsqlTransaction? tx = null)
        {
            bool locked = _inTxn.Value || tx != null;
            return WithLock(async () =>
            {
                await EnsureOpenAsync(ct).ConfigureAwait(false);
                var def = new CommandDefinition(sql, args, transaction: tx, commandType: commandType, cancellationToken: ct);
                return await Connection.QuerySingleOrDefaultAsync<T>(def).ConfigureAwait(false);
            }, locked, ct);
        }

        public Task<int> ExecuteAsync(string sql, object? args = null,
            CommandType? commandType = null, CancellationToken ct = default, NpgsqlTransaction? tx = null)
        {
            bool locked = _inTxn.Value || tx != null;
            return WithLock(async () =>
            {
                await EnsureOpenAsync(ct).ConfigureAwait(false);
                var def = new CommandDefinition(sql, args, transaction: tx, commandType: commandType, cancellationToken: ct);
                return await Connection.ExecuteAsync(def).ConfigureAwait(false);
            }, locked, ct);
        }

        public Task<int> ExecuteProcAsync(string procName, object? args = null,
            CancellationToken ct = default, NpgsqlTransaction? tx = null)
            => ExecuteAsync(procName, args, CommandType.StoredProcedure, ct, tx);

        public async Task<TResult> WithTransactionAsync<TResult>(Func<NpgsqlTransaction, Task<TResult>> action,
            IsolationLevel isolation = IsolationLevel.ReadCommitted, CancellationToken ct = default)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));

            // Полная эксклюзия на время транзакции.
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                _inTxn.Value = true; // разрешить реентерабельные вызовы Execute/Query внутри action

                await EnsureOpenAsync(ct).ConfigureAwait(false);
                await using var tx = await Connection.BeginTransactionAsync(isolation, ct).ConfigureAwait(false);

                try
                {
                    var result = await action(tx).ConfigureAwait(false);
                    await tx.CommitAsync(ct).ConfigureAwait(false);
                    return result;
                }
                catch
                {
                    try { await tx.RollbackAsync(ct).ConfigureAwait(false); } catch { /* ignore */ }
                    throw;
                }
            }
            finally
            {
                _inTxn.Value = false;
                _gate.Release();
            }
        }

        public Task WithTransactionAsync(Func<NpgsqlTransaction, Task> action,
            IsolationLevel isolation = IsolationLevel.ReadCommitted, CancellationToken ct = default)
            => WithTransactionAsync<object?>(async tx => { await action(tx).ConfigureAwait(false); return null; }, isolation, ct);
    }
}
