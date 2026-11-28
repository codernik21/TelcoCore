using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Telco.Subscriber.Infrastructure.Messaging
{
    public class AwsOptions
    {
        public const string SectionName = "Aws";

        public bool SqsEnabled { get; set; }
        public string? ServiceUrl { get; set; }
        public string Region { get; set; } = "us-east-1";
        public Dictionary<string, string> Queues { get; set; } = new();

        private static readonly string[] RequiredQueueKeys =
           { "DCBS", "FraudDetection", "CRM", "Analytics" };

        public void Validate()
        {
            if (!SqsEnabled) return;  

            if (string.IsNullOrWhiteSpace(Region))
                throw new InvalidOperationException("Aws:Region is required when SqsEnabled=true.");

            foreach (var key in RequiredQueueKeys)
            {
                if (!Queues.TryGetValue(key, out var name) || string.IsNullOrWhiteSpace(name))
                    throw new InvalidOperationException($"Aws:Queues:{key} is missing or empty.");
            }
        }
    }
}