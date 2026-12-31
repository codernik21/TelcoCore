using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Telco.Subscriber.Core.Entities
{
    public  class EdrStagingRecord
    {
        public Guid Id { get; init; }
        public string SubscriberId { get; init; } = string.Empty;
        public string EventType { get; init; } = string.Empty;
        public DateTimeOffset EventTimestamp { get; init; }
        public long DataVolumeBytes { get; init; }
        public int DurationSeconds { get; init; }
        [System.Text.Json.Serialization.JsonIgnore] public bool DcbsDelivered { get; init; }
        [System.Text.Json.Serialization.JsonIgnore] public bool FraudDelivered { get; init; }
        [System.Text.Json.Serialization.JsonIgnore] public bool CrmDelivered { get; init; }
        [System.Text.Json.Serialization.JsonIgnore] public bool AnalyticsDelivered { get; init; }

        public bool IsDelivered(string system) => system switch
        {
            "DCBS" => DcbsDelivered,
            "FraudDetection" => FraudDelivered,
            "CRM" => CrmDelivered,
            "Analytics" => AnalyticsDelivered,
            _ => throw new ArgumentOutOfRangeException(nameof(system))
        };
    }
}
