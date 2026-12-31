using Amazon.SQS;
using Telco.Subscriber.Core.Diagnostics;
using Amazon.SQS.Model;
using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using System.Text.Json;

namespace Telco.Subscriber.Infrastructure.Services
{
    public class EdrConsumerService : BackgroundService
    {
        private readonly IAmazonSQS _sqsClient;
        private readonly ILogger<EdrConsumerService> _logger;
        private readonly string _connectionString;
        private readonly string _queueName;
        private readonly string _systemName;
        private readonly TimeSpan _pollInterval;

        public EdrConsumerService(
            IAmazonSQS sqsClient,
            ILogger<EdrConsumerService> logger,
            string connectionString,
            string queueName,
            string systemName,
            TimeSpan? pollInterval = null)
        {
            _sqsClient = sqsClient;
            _logger = logger;
            _connectionString = connectionString;
            _queueName = queueName;
            _systemName = systemName;
            _pollInterval = pollInterval ?? TimeSpan.FromSeconds(5);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "EdrConsumerService started for {System} (queue: {Queue}).",
                _systemName, _queueName);

            var urlResponse = await _sqsClient.GetQueueUrlAsync(_queueName, stoppingToken);
            var queueUrl = urlResponse.QueueUrl;

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await PollAndProcessAsync(queueUrl, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex,
                        "Unhandled error in {System} consumer poll cycle.", _systemName);
                }

                await Task.Delay(_pollInterval, stoppingToken);
            }

            _logger.LogInformation("EdrConsumerService stopped for {System}.", _systemName);
        }

        private async Task PollAndProcessAsync(string queueUrl, CancellationToken ct)
        {
            var receiveResponse = await _sqsClient.ReceiveMessageAsync(new ReceiveMessageRequest
            {
                QueueUrl = queueUrl,
                MaxNumberOfMessages = 10,
                WaitTimeSeconds = 2,
                MessageAttributeNames = new List<string> { "traceparent", "tracestate" }
            }, ct);

            if (receiveResponse?.Messages is null || receiveResponse.Messages.Count == 0)
            {
                return;
            }

            _logger.LogInformation(
                "{System} consumer received {Count} message(s).",
                _systemName, receiveResponse.Messages.Count);

            foreach (var message in receiveResponse.Messages)
            {
                await ProcessMessageAsync(message, queueUrl, ct);
            }
        }

        private async Task ProcessMessageAsync(Message message, string queueUrl, CancellationToken ct)
        {
            string? ReadAttribute(string name) => message.MessageAttributes != null &&
                message.MessageAttributes.TryGetValue(name, out var value) ? value.StringValue : null;
            using var activity = TelcoTelemetry.StartConsumer("sqs.edr.consume", ReadAttribute("traceparent"), ReadAttribute("tracestate"));
            activity?.SetTag("messaging.destination.name", _queueName);
            Guid edrId;
            try
            {
                using var doc = JsonDocument.Parse(message.Body);
                edrId = doc.RootElement.GetProperty("Id").GetGuid();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Failed to parse EDR id from message {MessageId} for {System}. Leaving on queue for DLQ handling.",
                    message.MessageId, _systemName);
                return; // don't delete — let redrive policy handle poison messages
            }

            activity?.SetTag("edr.id", edrId.ToString());
            await using var conn = new NpgsqlConnection(_connectionString);

            const string dedupSql = """
                INSERT INTO processed_edrs (edr_id, downstream_system)
                VALUES (@EdrId, @System)
                ON CONFLICT (edr_id, downstream_system) DO NOTHING
                RETURNING edr_id;
                """;

            var insertedId = await conn.ExecuteScalarAsync<Guid?>(
                new CommandDefinition(dedupSql,
                    new { EdrId = edrId, System = _systemName },
                    cancellationToken: ct));

            if (insertedId is null)
            {
                _logger.LogInformation(
                    "Duplicate delivery detected: EDR {EdrId} already processed for {System}. Skipping, acking message.",
                    edrId, _systemName);
            }
            else
            {
                // Real processing goes here in production — for the POC, the insert
                // into processed_edrs above IS the unit of work.
                _logger.LogInformation(
                    "EDR {EdrId} processed for {System} (first delivery).",
                    edrId, _systemName);
            }

            // Ack (delete) in both cases — duplicate or fresh — since the message
            // was successfully handled either way. Only parse failures above skip
            // deletion, so poison messages eventually route to the DLQ via redrive policy.
            await _sqsClient.DeleteMessageAsync(new DeleteMessageRequest
            {
                QueueUrl = queueUrl,
                ReceiptHandle = message.ReceiptHandle
            }, ct);
        }
    }
}
