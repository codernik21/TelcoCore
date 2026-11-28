using System.Threading;
using System.Threading.Tasks;
using Telco.Subscriber.Core.Entities;

namespace Telco.Subscriber.Core.Messaging
{
    public interface IEdrPublisher
    {
        Task PublishAsync(EdrStagingRecord edr, string downstreamSystem, CancellationToken ct);
    }
}