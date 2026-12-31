using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Telco.Subscriber.Core.Diagnostics;

public static class TelcoTelemetry
{
    public const string Name = "TelcoCore";
    public static readonly ActivitySource Source = new(Name);
    public static readonly Meter Meter = new(Name);
    public static readonly Counter<long> Deliveries = Meter.CreateCounter<long>("telcocore.deliveries");
    public static readonly Counter<long> KafkaEvents = Meter.CreateCounter<long>("telcocore.kafka.events");

    public static Activity? StartConsumer(string operation, string? parent, string? state = null) =>
        ActivityContext.TryParse(parent, state, true, out var context)
            ? Source.StartActivity(operation, ActivityKind.Consumer, context)
            : Source.StartActivity(operation, ActivityKind.Consumer);
}
