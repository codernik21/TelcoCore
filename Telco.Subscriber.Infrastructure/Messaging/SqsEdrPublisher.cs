using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Amazon.SQS;
using Amazon.SQS.Model;
using Microsoft.Extensions.Logging;
using Telco.Subscriber.Core.Entities;
using Telco.Subscriber.Core.Messaging;

namespace Telco.Subscriber.Infrastructure.Messaging
{
    public class SqsEdrPublisher : IEdrPublisher
    {
        private readonly IAmazonSQS _sqsClient;
        private readonly AwsOptions _awsOptions;
        private readonly ILogger<SqsEdrPublisher> _logger;

        public SqsEdrPublisher(
            IAmazonSQS sqsClient,
            Microsoft.Extensions.Options.IOptions<AwsOptions> awsOptions,
            ILogger<SqsEdrPublisher> logger)
        {
            _sqsClient = sqsClient;
            _awsOptions = awsOptions.Value;
            _logger = logger;
        }

        public async Task PublishAsync(EdrStagingRecord edr, string downstreamSystem, CancellationToken ct)
        {
            if (!_awsOptions.Queues.TryGetValue(downstreamSystem, out var queueName))
            {
                throw new InvalidOperationException(
                    $"No queue configured for downstream system '{downstreamSystem}'.");
            }

            // Resolve queue URL from name — LocalStack and real AWS both support this
            var urlResponse = await _sqsClient.GetQueueUrlAsync(queueName, ct);

            var payload = JsonSerializer.Serialize(edr);

            var request = new SendMessageRequest
            {
                QueueUrl = urlResponse.QueueUrl,
                MessageBody = payload
            };

            var response = await _sqsClient.SendMessageAsync(request, ct);

            _logger.LogInformation(
                "Published EDR {EdrId} -> {System} (Queue: {QueueName}, MessageId: {MessageId})",
                edr.Id, downstreamSystem, queueName, response.MessageId);
        }
    }
}