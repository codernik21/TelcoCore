
using Telco.Subscriber.Core.Entities;

namespace Telco.Subscriber.Core.Repositories
{
    public interface IAuditLogRepository
    {
        Task InsertAsync(EdrAuditLog log, CancellationToken ct = default);
    }
}
