

namespace Telco.Subscriber.Core.Entities
{
    public class EdrAuditLog
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid EdrId { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public string DownstreamSystem { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string? ErrorMessage { get; set; }
    }
}
