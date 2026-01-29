using MassTransit;
using Microsoft.Extensions.Hosting;
using RabbitMQAzure1.Contracts;
using System.Diagnostics;
using System.Diagnostics.Metrics;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Keep the names aligned with ServiceDefaults (it listens to builder.Environment.ApplicationName).
var telemetryName = builder.Environment.ApplicationName;
var activitySource = new ActivitySource(telemetryName);
var meter = new Meter(telemetryName);

var ordersPublished = meter.CreateCounter<long>(
    name: "orders_published",
    unit: "{orders}",
    description: "Number of OrderSubmitted messages published");

var publishDurationMs = meter.CreateHistogram<double>(
    name: "order_publish_duration_ms",
    unit: "ms",
    description: "Time spent publishing OrderSubmitted messages");

var rabbitMqSettings = RabbitMqConnectionOptions.FromConfiguration(builder.Configuration);

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddMassTransit(x =>
{
    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host(rabbitMqSettings.Host, rabbitMqSettings.Port, rabbitMqSettings.VirtualHost, h =>
        {
            h.Username(rabbitMqSettings.Username);
            h.Password(rabbitMqSettings.Password);
        });
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.Logger.LogInformation(
    "RabbitMQ configured: {Host}:{Port} vhost={VirtualHost} user={Username}",
    rabbitMqSettings.Host,
    rabbitMqSettings.Port,
    rabbitMqSettings.VirtualHost,
    rabbitMqSettings.Username);

Console.WriteLine(
    $"[ProducerApi] RabbitMQ configured: {rabbitMqSettings.Host}:{rabbitMqSettings.Port} vhost={rabbitMqSettings.VirtualHost} user={rabbitMqSettings.Username}");

var aspireOtlp = Environment.GetEnvironmentVariable("ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL");
var otelOtlp = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");

app.Logger.LogInformation(
    "OTLP endpoints: ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL={AspireOtlp} OTEL_EXPORTER_OTLP_ENDPOINT={OtelOtlp}",
    aspireOtlp,
    otelOtlp);

Console.WriteLine(
    $"[ProducerApi] OTLP endpoints: ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL={aspireOtlp ?? "<null>"} OTEL_EXPORTER_OTLP_ENDPOINT={otelOtlp ?? "<null>"}");

app.MapGet("/", () => Results.Ok(new
{
    service = "producerapi",
    endpoints = new[] { "/orders (POST)", "/orders/{orderId} (GET)", "/health", "/alive", "/openapi/v1.json" }
}));

app.MapPost("/orders", async (IPublishEndpoint publishEndpoint, ILogger<Program> logger) =>
{
    var orderId = Guid.NewGuid();
    var submittedAt = DateTimeOffset.UtcNow;

    Console.WriteLine($"[ProducerApi] POST /orders -> creating orderId={orderId} submittedAt={submittedAt:O}");
    logger.LogInformation("Creating order {OrderId} at {SubmittedAt}", orderId, submittedAt);

    using var activity = activitySource.StartActivity("orders.publish", ActivityKind.Producer);
    activity?.SetTag("messaging.system", "rabbitmq");
    activity?.SetTag("messaging.operation", "publish");
    activity?.SetTag("messaging.destination.kind", "exchange");
    activity?.SetTag("messaging.destination.name", nameof(OrderSubmitted));
    activity?.SetTag("order.id", orderId);

    var sw = Stopwatch.StartNew();

    try
    {
        logger.LogInformation("Publishing {MessageType} for order {OrderId}", nameof(OrderSubmitted), orderId);

        await publishEndpoint.Publish(new OrderSubmitted(orderId, submittedAt));

        sw.Stop();

        ordersPublished.Add(
            1,
            new KeyValuePair<string, object?>("messaging.system", "rabbitmq"),
            new KeyValuePair<string, object?>("messaging.destination.name", nameof(OrderSubmitted)));

        publishDurationMs.Record(
            sw.Elapsed.TotalMilliseconds,
            new KeyValuePair<string, object?>("messaging.system", "rabbitmq"),
            new KeyValuePair<string, object?>("messaging.destination.name", nameof(OrderSubmitted)));

        Console.WriteLine($"[ProducerApi] Published OrderSubmitted orderId={orderId} in {sw.Elapsed.TotalMilliseconds:n1}ms");
        logger.LogInformation("Published OrderSubmitted {OrderId} in {PublishDurationMs}ms", orderId, sw.Elapsed.TotalMilliseconds);

        return Results.Accepted($"/orders/{orderId}", new { orderId });
    }
    catch (Exception ex)
    {
        sw.Stop();

        activity?.SetTag("exception.type", ex.GetType().FullName);
        activity?.SetTag("exception.message", ex.Message);
        activity?.SetTag("exception.stacktrace", ex.ToString());
        activity?.SetStatus(ActivityStatusCode.Error, ex.Message);

        Console.WriteLine($"[ProducerApi] ERROR publishing OrderSubmitted orderId={orderId}: {ex.Message}");
        logger.LogError(ex, "Failed to publish OrderSubmitted {OrderId}", orderId);

        return Results.Problem("Failed to publish order.");
    }
});

app.MapGet("/orders/{orderId:guid}", (Guid orderId) => Results.Ok(new { orderId }));

app.MapDefaultEndpoints();

app.Run();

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

        // MassTransit expects "/" for the default vhost.
        var virtualHost = string.IsNullOrWhiteSpace(uri.AbsolutePath) ? "/" : uri.AbsolutePath;

        return new RabbitMqConnectionOptions(uri.Host, port, virtualHost, username, password);
    }
}
