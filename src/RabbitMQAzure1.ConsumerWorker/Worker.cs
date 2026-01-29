using MassTransit;
using RabbitMQAzure1.Contracts;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace RabbitMQAzure1.ConsumerWorker;

public sealed class OrderSubmittedConsumer(ILogger<OrderSubmittedConsumer> logger) : IConsumer<OrderSubmitted>
{
    private static readonly string TelemetryName = typeof(OrderSubmittedConsumer).Assembly.GetName().Name!;
    private static readonly ActivitySource ActivitySource = new(TelemetryName);
    private static readonly Meter Meter = new(TelemetryName);

    private static readonly Counter<long> OrdersConsumed = Meter.CreateCounter<long>(
        name: "orders_consumed",
        unit: "{orders}",
        description: "Number of OrderSubmitted messages consumed");

    private static readonly Histogram<double> ConsumeDurationMs = Meter.CreateHistogram<double>(
        name: "order_consume_duration_ms",
        unit: "ms",
        description: "Time spent in the consumer for OrderSubmitted messages");

    private static readonly Histogram<double> OrderLagMs = Meter.CreateHistogram<double>(
        name: "order_lag_ms",
        unit: "ms",
        description: "Lag between message SubmittedAt and when the consumer receives it");

    public Task Consume(ConsumeContext<OrderSubmitted> context)
    {
        var receivedAt = DateTimeOffset.UtcNow;

        Console.WriteLine(
            $"[ConsumerWorker] Received OrderSubmitted orderId={context.Message.OrderId} submittedAt={context.Message.SubmittedAt:O} receivedAt={receivedAt:O}");

        logger.LogInformation(
            "Consuming OrderSubmitted {OrderId} submittedAt={SubmittedAt} receivedAt={ReceivedAt}",
            context.Message.OrderId,
            context.Message.SubmittedAt,
            receivedAt);

        using var activity = ActivitySource.StartActivity("orders.consume", ActivityKind.Consumer);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.operation", "process");
        activity?.SetTag("messaging.destination.name", nameof(OrderSubmitted));
        activity?.SetTag("order.id", context.Message.OrderId);

        var sw = Stopwatch.StartNew();

        try
        {
            // Your real processing work would go here.
            return Task.CompletedTask;
        }
        catch (Exception ex)
        {
            activity?.SetTag("exception.type", ex.GetType().FullName);
            activity?.SetTag("exception.message", ex.Message);
            activity?.SetTag("exception.stacktrace", ex.ToString());
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);

            Console.WriteLine(
                $"[ConsumerWorker] ERROR processing OrderSubmitted orderId={context.Message.OrderId}: {ex.Message}");

            logger.LogError(ex, "Error consuming OrderSubmitted {OrderId}", context.Message.OrderId);

            throw;
        }
        finally
        {
            sw.Stop();

            var lagMs = (receivedAt - context.Message.SubmittedAt).TotalMilliseconds;

            OrdersConsumed.Add(
                1,
                new KeyValuePair<string, object?>("messaging.system", "rabbitmq"),
                new KeyValuePair<string, object?>("messaging.destination.name", nameof(OrderSubmitted)));

            ConsumeDurationMs.Record(
                sw.Elapsed.TotalMilliseconds,
                new KeyValuePair<string, object?>("messaging.system", "rabbitmq"),
                new KeyValuePair<string, object?>("messaging.destination.name", nameof(OrderSubmitted)));

            OrderLagMs.Record(
                lagMs,
                new KeyValuePair<string, object?>("messaging.system", "rabbitmq"),
                new KeyValuePair<string, object?>("messaging.destination.name", nameof(OrderSubmitted)));

            Console.WriteLine(
                $"[ConsumerWorker] Finished OrderSubmitted orderId={context.Message.OrderId} in {sw.Elapsed.TotalMilliseconds:n1}ms (lag {lagMs:n1}ms)");

            logger.LogInformation(
                "Finished OrderSubmitted {OrderId} in {ConsumeDurationMs}ms (lag {LagMs}ms)",
                context.Message.OrderId,
                sw.Elapsed.TotalMilliseconds,
                lagMs);
        }
    }
}

internal sealed record RabbitMqConnectionOptions(string Host, ushort Port, string VirtualHost, string Username, string Password)
{
    public static RabbitMqConnectionOptions FromConfiguration(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("rabbitmq")
            ?? "amqp://guest:guest@localhost:5672/";

        var uri = new Uri(connectionString);

        var username = "guest";
        var password = "guest";

        if (!string.IsNullOrWhiteSpace(uri.UserInfo))
        {
            var parts = uri.UserInfo.Split(':', 2);
            username = Uri.UnescapeDataString(parts[0]);
            password = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : "";
        }

        var port = (ushort)(uri.Port > 0 ? uri.Port : 5672);
        var virtualHost = string.IsNullOrWhiteSpace(uri.AbsolutePath) ? "/" : uri.AbsolutePath;

        return new RabbitMqConnectionOptions(uri.Host, port, virtualHost, username, password);
    }
}
