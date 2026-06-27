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
    }
}
