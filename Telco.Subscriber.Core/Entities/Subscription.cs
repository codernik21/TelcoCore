namespace Telco.Subscriber.Core.Entities
{
    public class Subscription : BaseEntity
    {
        public Guid AccountId { get; set; }
        public string MSISDN { get; set; } = string.Empty;
        public string ICCID { get; set; } = string.Empty;
        public string PlanCode { get; set; } = string.Empty;
        public ServiceStatus ServiceStatus { get; set; }
        public DateTime ActivationDate { get; set; }

        // Navigation
        public Account Account { get; set; } = null!;
        public ICollection<Contract> Contracts { get; set; } = new List<Contract>();
    }
}