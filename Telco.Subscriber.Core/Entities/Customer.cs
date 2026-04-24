using Telco.Subscriber.Core.Enums;

namespace Telco.Subscriber.Core.Entities
{
    public abstract class Customer : BaseEntity
    {
        public string ?Email { get; set; }
        public string ?PhoneNumber { get; set; }

        public CustomerStatus Status { get; set; }

        public ICollection<Account> Accounts { get; set; } = new List<Account>();

    }
}