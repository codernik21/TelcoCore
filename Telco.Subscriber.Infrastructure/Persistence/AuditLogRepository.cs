using Dapper;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Telco.Subscriber.Core.Entities;
using Telco.Subscriber.Core.Repositories;

namespace Telco.Subscriber.Infrastructure.Persistence
{
    public class AuditLogRepository : IAuditLogRepository
    {
        private readonly string _connectionString;

        public AuditLogRepository(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("TelcoCoreDb")
                ?? throw new InvalidOperationException(
                    "Connection string 'TelcoCoreDb' is not configured.");
        }

        public async Task InsertAsync(EdrAuditLog log, CancellationToken ct = default)
        {
            const string sql = """
                INSERT INTO edr_audit_logs
                    (id, edr_id, created_at, downstream_system, action, status, error_message)
                VALUES
                    (@Id, @EdrId, @CreatedAt, @DownstreamSystem, @Action, @Status, @ErrorMessage)
                """;

            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.ExecuteAsync(new CommandDefinition(sql, log, cancellationToken: ct));
        }
    }
}