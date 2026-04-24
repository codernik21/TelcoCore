namespace Telco.Subscriber.Core.Entities
{
    public class ResidentialCustomer : Customer
    {
        public string FullName { get; set; } = string.Empty;
        public string NationalId { get; set; } = string.Empty;
    }
}