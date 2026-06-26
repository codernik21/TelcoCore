using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Telco.Subscriber.Core.Entities;
using Telco.Subscriber.Core.Repositories;

namespace Telco.Subscriber.Infrastructure.Services
{
    public class EdrPollerService : BackgroundService
    {
        private readonly ILogger<EdrPollerService> _logger;
        private readonly IAuditLogRepository _auditLogRepository;
        private readonly string _connectionString;
        private readonly bool _sqsEnabled;
        private readonly string _sqsQueueUrl;
        private readonly TimeSpan _interval;

        private static readonly string[] DownstreamSystems =
            ["DCBS", "FraudDetection", "CRM", "Analytics"];

        public EdrPollerService(
            ILogger<EdrPollerService> logger,
            IAuditLogRepository auditLogRepository,
            IConfiguration configuration)
        {
            _logger = logger;
            _auditLogRepository = auditLogRepository;

            _connectionString = configuration.GetConnectionString("TelcoCoreDb")
                ?? throw new InvalidOperationException(
                    "Connection string 'TelcoCoreDb' not found.");

            _sqsEnabled = configuration.GetValue<bool>("Aws:SqsEnabled");
            _sqsQueueUrl = configuration.GetValue<string>("Aws:SqsQueueUrl") ?? string.Empty;

            var intervalSeconds = configuration.GetValue<int>("EdrPoller:IntervalSeconds", 5);
            _interval = TimeSpan.FromSeconds(intervalSeconds);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("EdrPollerService started. Interval: {Interval}s",
                _interval.TotalSeconds);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await PollAndProcessAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Unhandled error in EdrPollerService poll cycle.");
                }

                await Task.Delay(_interval, stoppingToken);
            }

            _logger.LogInformation("EdrPollerService stopped.");
        }

        private async Task PollAndProcessAsync(CancellationToken ct)
        {
            await using var conn = new NpgsqlConnection(_connectionString);

            // 1. Fetch unprocessed EDRs
            const string fetchSql = """
                SELECT id, msisdn, event_type, event_timestamp, usage_mb, duration_seconds
                FROM edr_staging_records
                WHERE is_processed = false
                ORDER BY event_timestamp ASC
                LIMIT 100
                """;

            var edrs = (await conn.QueryAsync<EdrStagingRecord>(
                new CommandDefinition(fetchSql, cancellationToken: ct))).ToList();

            if (edrs.Count == 0)
            {
                _logger.LogDebug("No unprocessed EDRs found.");
                return;
            }

            _logger.LogInformation("Fetched {Count} unprocessed EDRs.", edrs.Count);

            foreach (var edr in edrs)
            {
                await ProcessEdrAsync(edr, conn, ct);
            }
        }

        private async Task ProcessEdrAsync(
            EdrStagingRecord edr,
            NpgsqlConnection conn,
            CancellationToken ct)
        {
            foreach (var system in DownstreamSystems)
            {
                var auditLog = new EdrAuditLog
                {
                    EdrId = edr.Id,
                    DownstreamSystem = system,
                    Action = "FAN_OUT",
                    Status = "DELIVERED",
                    CreatedAt = DateTimeOffset.UtcNow
                };

                try
                {
                    if (_sqsEnabled)
                    {
                        // SQS publish will go here — guarded for local dev
                        _logger.LogInformation(
                            "SQS publish placeholder: EDR {EdrId} → {System}",
                            edr.Id, system);
                    }

                    await _auditLogRepository.InsertAsync(auditLog, ct);

                    _logger.LogInformation(
                        "Audit logged: EDR {EdrId} → {System} → {Status}",
                        edr.Id, system, auditLog.Status);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex,
                        "Failed to process EDR {EdrId} for system {System}.",
                        edr.Id, system);

                    // Log failure audit entry
                    var failLog = new EdrAuditLog
                    {
                        EdrId = edr.Id,
                        DownstreamSystem = system,
                        Action = "FAN_OUT",
                        Status = "FAILED",
                        ErrorMessage = ex.Message,
                        CreatedAt = DateTimeOffset.UtcNow
                    };

                    await _auditLogRepository.InsertAsync(failLog, ct);
                }
            }

            // 2. Mark EDR as processed
            const string updateSql = """
                UPDATE edr_staging_records
                SET is_processed = true
                WHERE id = @Id
                """;

            await conn.ExecuteAsync(new CommandDefinition(updateSql, new { edr.Id },
                cancellationToken: ct));
        }
    }

    // Internal staging record — not a Core entity, lives in Infrastructure
    internal sealed record EdrStagingRecord(
        Guid Id,
        string Msisdn,
        string EventType,
        DateTimeOffset EventTimestamp,
        decimal UsageMb,
        int DurationSeconds
    );
}
