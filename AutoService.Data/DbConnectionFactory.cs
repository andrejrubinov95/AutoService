using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace AutoService.Data
{
    public interface IDbConnectionFactory
    {
        IDbConnection Create();                                // неоткрытое подключение
        Task<IDbConnection> CreateOpenAsync(CancellationToken ct = default); // сразу открытое
        string BuildConnectionString();                        // на всякий случай
    }

    public sealed class DbConnectionFactory : IDbConnectionFactory
    {
        private readonly IConfiguration _cfg;
        private readonly string _connString;

        public DbConnectionFactory(IConfiguration cfg)
        {
            _cfg = cfg;
            _connString = BuildConnectionString();
        }

        public string BuildConnectionString()
        {
            var db = _cfg.GetSection("Db");

            var csb = new NpgsqlConnectionStringBuilder
            {
                Host = db["Host"],
                Port = int.TryParse(db["Port"], out var p) ? p : 5432,
                Database = db["Database"],
                Username = db["Username"],
                Password = db["Password"],   // хранится в user-secrets
                IncludeErrorDetail = true,
                Pooling = true,
                ApplicationName = "AutoService.App",
                Timeout = int.TryParse(db["ConnectionTimeout"], out var ct) ? ct : 15,
                CommandTimeout = int.TryParse(db["CommandTimeout"], out var cmdt) ? cmdt : 30,
                // SSL: можно переопределить в appsettings (Require/Prefer/Disable)
                SslMode = Enum.TryParse(db["SslMode"], ignoreCase: true, out SslMode ssl)
                           ? ssl : SslMode.Prefer,
                TrustServerCertificate = bool.TryParse(db["TrustServerCertificate"], out var tsc) && tsc
            };

            // Удобный search_path: сначала наши схемы, затем public
            if (!string.IsNullOrWhiteSpace(db["SearchPath"]))
                csb.SearchPath = db["SearchPath"];
            else
                csb.SearchPath = "ref,doc,inv,rpt,audit,public";

            return csb.ToString();
        }

        public IDbConnection Create()
        {
            // Возвращаем НЕ открытое подключение — вызывающий решает, когда открыть
            return new NpgsqlConnection(_connString);
        }

        public async Task<IDbConnection> CreateOpenAsync(CancellationToken ct = default)
        {
            var conn = new NpgsqlConnection(_connString);
            await conn.OpenAsync(ct).ConfigureAwait(false);
            return conn;
        }
    }
}
