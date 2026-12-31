using Dapper;
using Telco.Subscriber.Core.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Telco.Subscriber.Core.Entities;
using Telco.Subscriber.Core.Repositories;
using Telco.Subscriber.Core.Messaging;

namespace Telco.Subscriber.Infrastructure.Services
{
    public class EdrPollerService : BackgroundService
    {
        private readonly ILogger<EdrPollerService> _logger;
        private readonly IAuditLogRepository _auditLogRepository;
        private readonly IEdrPublisher _edrPublisher;
        private readonly string _connectionString;
        private readonly TimeSpan _interval;

        private static readonly string[] DownstreamSystems =
            ["DCBS", "FraudDetection", "CRM", "Analytics"];

        public EdrPollerService(
            ILogger<EdrPollerService> logger,
            IAuditLogRepository auditLogRepository,
            IEdrPublisher edrPublisher,
            IConfiguration configuration)
        {
            _logger = logger;
            _auditLogRepository = auditLogRepository;
            _edrPublisher = edrPublisher;

            _connectionString = configuration.GetConnectionString("TelcoCoreDb")
                ?? throw new InvalidOperationException(
                    "Connection string 'TelcoCoreDb' not found.");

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

            const string fetchSql = """
                SELECT id, subscriber_id AS SubscriberId, event_type AS EventType, event_timestamp AS EventTimestamp,
                       data_volume_bytes AS DataVolumeBytes, duration_seconds AS DurationSeconds,
                       dcbs_delivered AS DcbsDelivered, fraud_delivered AS FraudDelivered,
                       crm_delivered AS CrmDelivered, analytics_delivered AS AnalyticsDelivered
                FROM edr_staging_records
                WHERE dcbs_delivered = false 
                   OR fraud_delivered = false 
                   OR crm_delivered = false 
                   OR analytics_delivered = false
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
            var columnMap = new Dictionary<string, string>
            {
                ["DCBS"] = "dcbs_delivered",
                ["FraudDetection"] = "fraud_delivered",
                ["CRM"] = "crm_delivered",
                ["Analytics"] = "analytics_delivered"
            };

            using var activity = TelcoTelemetry.Source.StartActivity("edr.fanout");
            activity?.SetTag("edr.id", edr.Id.ToString());
            foreach (var system in DownstreamSystems)
            {
                if (edr.IsDelivered(system)) continue;
                var auditLog = new EdrAuditLog
                {
                    EdrId = edr.Id,
                    DownstreamSystem = system,
                    Action = "FAN_OUT",
                    Status = "SUCCESS",
                    CreatedAt = DateTimeOffset.UtcNow
                };
                try
                {
                    await _edrPublisher.PublishAsync(edr, system, ct);

                    await conn.ExecuteAsync(new CommandDefinition(
                        $"UPDATE edr_staging_records SET {columnMap[system]} = true WHERE id = @Id",
                        new { edr.Id }, cancellationToken: ct));

                    await _auditLogRepository.InsertAsync(auditLog, ct);
                    TelcoTelemetry.Deliveries.Add(1, new KeyValuePair<string, object?>("system", system),
                        new KeyValuePair<string, object?>("status", "success"));
                    _logger.LogInformation(
                        "Audit logged: EDR {EdrId} → {System} → {Status}",
                        edr.Id, system, auditLog.Status);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    _logger.LogError(ex,
                        "Failed to process EDR {EdrId} for system {System}.",
                        edr.Id, system);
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
                    TelcoTelemetry.Deliveries.Add(1, new KeyValuePair<string, object?>("system", system),
                        new KeyValuePair<string, object?>("status", "failed"));
                }
            }
          
        }
    }
}