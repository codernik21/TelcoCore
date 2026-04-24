using Telco.Subscriber.Core.Enums;

namespace Telco.Subscriber.Core.Entities
{
    public abstract class Contract : BaseEntity
    {
        public string ContractNumber { get; set; } = string.Empty;
        public Guid SubscriptionId { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public int ContractTermMonths { get; set; }
        public bool IsRenewable { get; set; }
        public bool AutoRenew { get; set; }
        public ContractStatus Status { get; set; }
        public decimal EarlyTerminationCharge { get; set; }
        public DateTime? TerminationDate { get; set; }

        // Navigation
        public Subscription Subscription { get; set; } = null!;
    }
}