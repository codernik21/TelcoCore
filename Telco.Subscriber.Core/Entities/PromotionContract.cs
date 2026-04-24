namespace Telco.Subscriber.Core.Entities
{
    public class PromotionContract : Contract
    {
        public string PromotionCode { get; set; } = string.Empty;
        public PromotionType PromotionType { get; set; }
        public decimal? DiscountPercentage { get; set; }
        public int? BonusQuotaMB { get; set; }
        public bool IsUnlimitedSpeed { get; set; }
    }
}