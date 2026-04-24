namespace Telco.Subscriber.Core.Entities
{
    public class DeviceContract : Contract
    {
        public string DeviceName { get; set; } = string.Empty;
        public string IMEI { get; set; } = string.Empty;
        public decimal DeviceCost { get; set; }
        public decimal MonthlyInstalment { get; set; }
        public decimal RemainingAmount { get; set; }
    }
}