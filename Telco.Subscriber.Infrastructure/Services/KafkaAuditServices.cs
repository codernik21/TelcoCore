using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Telco.Subscriber.Core.Diagnostics;

namespace Telco.Subscriber.Infrastructure.Services;

public sealed class DeliveryAuditEvent
{
    public Guid Id { get; set; }
    public Guid EdrId { get; set; }
    public string DownstreamSystem { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class KafkaAuditRelay(IConfiguration config, ILogger<KafkaAuditRelay> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var producer = new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = config["Kafka:BootstrapServers"],
            EnableIdempotence = true,
            Acks = Acks.All,
            MessageTimeoutMs = 10000
        }).Build();
        var topic = config["Kafka:Topic"] ?? "telcocore.delivery-audit";
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var conn = new NpgsqlConnection(config.GetConnectionString("TelcoCoreDb"));
                var pending = await conn.QueryAsync<DeliveryAuditEvent>(new CommandDefinition("""
                    SELECT id, edr_id AS EdrId, downstream_system AS DownstreamSystem, status, created_at AS CreatedAt
                    FROM edr_audit_logs WHERE kafka_published_at IS NULL ORDER BY created_at LIMIT 100
                    """, cancellationToken: ct));
                foreach (var item in pending)
                {
                    using var activity = TelcoTelemetry.Source.StartActivity("kafka.audit.publish", ActivityKind.Producer);
                    activity?.SetTag("messaging.destination.name", topic);
                    activity?.SetTag("edr.id", item.EdrId.ToString());
                    var headers = new Headers();
                    if (activity?.Id is { } traceparent)
                        headers.Add("traceparent", Encoding.UTF8.GetBytes(traceparent));
                    if (activity?.TraceStateString is { } state)
                        headers.Add("tracestate", Encoding.UTF8.GetBytes(state));
                    // Use EDR ID as partition key, audit ID as idempotency key. Never publish error text or subscriber data.
                    await producer.ProduceAsync(topic, new Message<string, string>
                    {
                        Key = item.EdrId.ToString(),
                        Value = JsonSerializer.Serialize(item),
                        Headers = headers
                    }, ct);
                    await conn.ExecuteAsync(new CommandDefinition("""
                        UPDATE edr_audit_logs SET kafka_published_at = now() WHERE id = @Id
                        """, new { item.Id }, cancellationToken: ct));
                    TelcoTelemetry.KafkaEvents.Add(1, new KeyValuePair<string, object?>("operation", "publish"));
                    logger.LogInformation("Kafka audit event {AuditId} published for EDR {EdrId}", item.Id, item.EdrId);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Kafka audit relay failed; pending rows will be retried.");
            }
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }
    }
}

public sealed class KafkaAuditConsumer(IConfiguration config, ILogger<KafkaAuditConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        // Consumer is blocking; yield before the first poll so host startup can complete.
        await Task.Yield();
        var topic = config["Kafka:Topic"] ?? "telcocore.delivery-audit";
        while (!ct.IsCancellationRequested)
        {
            using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
            {
                BootstrapServers = config["Kafka:BootstrapServers"],
                GroupId = config["Kafka:GroupId"] ?? "telcocore-audit-projection",
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false,
                EnableAutoOffsetStore = false
            }).Build();
            consumer.Subscribe(topic);
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var message = consumer.Consume(ct);
                    if (message?.Message is null) continue;
                    var headers = message.Message.Headers;
                    string? ReadHeader(string name) => headers != null && headers.TryGetLastBytes(name, out var bytes)
                        && bytes != null ? Encoding.UTF8.GetString(bytes) : null;
                    using var activity = TelcoTelemetry.StartConsumer("kafka.audit.consume", ReadHeader("traceparent"), ReadHeader("tracestate"));
                    activity?.SetTag("messaging.destination.name", topic);
                    await using var conn = new NpgsqlConnection(config.GetConnectionString("TelcoCoreDb"));
                    DeliveryAuditEvent? item = null;
                    try
                    {
                        item = JsonSerializer.Deserialize<DeliveryAuditEvent>(message.Message.Value ?? "");
                    }
                    catch (JsonException) { /* quarantine below */ }
                    if (item is null || item.Id == Guid.Empty || item.EdrId == Guid.Empty ||
                        item.Status is not ("SUCCESS" or "FAILED") ||
                        item.DownstreamSystem is not ("DCBS" or "FraudDetection" or "CRM" or "Analytics"))
                    {
                        await conn.ExecuteAsync(new CommandDefinition("""
                            INSERT INTO kafka_audit_quarantine(topic, partition_id, message_offset)
                            VALUES (@Topic, @Partition, @Offset) ON CONFLICT DO NOTHING
                            """, new { message.Topic, Partition = message.Partition.Value, Offset = message.Offset.Value }, cancellationToken: ct));
                        logger.LogWarning("Quarantined invalid Kafka audit event at {PartitionOffset}", message.TopicPartitionOffset);
                    }
                    else
                    {
                        await conn.ExecuteAsync(new CommandDefinition("""
                            INSERT INTO kafka_delivery_events(id, edr_id, downstream_system, status, created_at)
                            VALUES (@Id, @EdrId, @DownstreamSystem, @Status, @CreatedAt) ON CONFLICT (id) DO NOTHING
                            """, item, cancellationToken: ct));
                        activity?.SetTag("edr.id", item.EdrId.ToString());
                        TelcoTelemetry.KafkaEvents.Add(1, new KeyValuePair<string, object?>("operation", "consume"));
                        logger.LogInformation("Kafka audit projection handled event {AuditId}", item.Id);
                    }
                    consumer.Commit(message); // only after durable projection or quarantine
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                // Recreate consumer from last committed offset; do not advance past failed DB writes.
                logger.LogWarning(ex, "Kafka audit consumer failed; restarting from committed offset.");
            }
            finally
            {
                consumer.Close();
            }
            if (!ct.IsCancellationRequested) await Task.Delay(TimeSpan.FromSeconds(5), ct);
        }
    }
}
