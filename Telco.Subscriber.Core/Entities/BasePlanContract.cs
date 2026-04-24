namespace Telco.Subscriber.Core.Entities
{
    public class BasePlanContract : Contract
    {
        public string PlanName { get; set; } = string.Empty;
        public decimal MonthlyCharge { get; set; }
        public int DataQuotaMB { get; set; }
        public int VoiceMinutes { get; set; }
        public int RenewalCount { get; set; }
        public DateTime NextRenewalDate { get; set; }
    }
}