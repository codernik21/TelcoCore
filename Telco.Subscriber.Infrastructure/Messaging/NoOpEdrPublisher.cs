using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Telco.Subscriber.Core.Entities;
using Telco.Subscriber.Core.Messaging;

namespace Telco.Subscriber.Infrastructure.Messaging
{
    public class NoOpEdrPublisher : IEdrPublisher
    {
        private readonly ILogger<NoOpEdrPublisher> _logger;

        public NoOpEdrPublisher(ILogger<NoOpEdrPublisher> logger)
        {
            _logger = logger;
        }

        public Task PublishAsync(EdrStagingRecord edr, string downstreamSystem, CancellationToken ct)
        {
            _logger.LogInformation(
                "NoOp publish: EDR {EdrId} -> {System} (SqsEnabled=false, LocalStack/dry-run mode)",
                edr.Id, downstreamSystem);

            return Task.CompletedTask;
        }
    }
}