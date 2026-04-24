namespace Telco.Subscriber.Core.Entities
{
    public class CorporateCustomer : Customer
    {
        public string CompanyName { get; set; } = string.Empty;
        public string CRNumber { get; set; } = string.Empty;
        public string ContactPerson { get; set; } = string.Empty;
    }
}
