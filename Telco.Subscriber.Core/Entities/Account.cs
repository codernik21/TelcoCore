using Telco.Subscriber.Core.Enums;

namespace Telco.Subscriber.Core.Entities
{
    public abstract class Account : BaseEntity
    {
        public string AccountNumber { get; set; }=string.Empty;

        public Guid CustomerId { get; set; }
        
        public AccountType AccountType { get; set; }

        public AccountStatus AccountStatus { get; set; }

        public decimal? CreditLimit { get; set; }

        public decimal Balance { get; set; }

        public Customer? Customer { get; set; }

        public Subscription? Subscription { get; set; }
    }
}