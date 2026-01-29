using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQAzure1.ConsumerWorker;

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

var rabbitMqSettings = RabbitMqConnectionOptions.FromConfiguration(builder.Configuration);

builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<OrderSubmittedConsumer>();

    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host(rabbitMqSettings.Host, rabbitMqSettings.Port, rabbitMqSettings.VirtualHost, h =>
        {
            h.Username(rabbitMqSettings.Username);
            h.Password(rabbitMqSettings.Password);
        });

        cfg.ConfigureEndpoints(context);
    });
});

var host = builder.Build();

var startupLogger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
startupLogger.LogInformation(
    "RabbitMQ configured: {Host}:{Port} vhost={VirtualHost} user={Username}",
    rabbitMqSettings.Host,
    rabbitMqSettings.Port,
    rabbitMqSettings.VirtualHost,
    rabbitMqSettings.Username);

Console.WriteLine(
    $"[ConsumerWorker] RabbitMQ configured: {rabbitMqSettings.Host}:{rabbitMqSettings.Port} vhost={rabbitMqSettings.VirtualHost} user={rabbitMqSettings.Username}");

var aspireOtlp = Environment.GetEnvironmentVariable("ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL");
var otelOtlp = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");

startupLogger.LogInformation(
    "OTLP endpoints: ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL={AspireOtlp} OTEL_EXPORTER_OTLP_ENDPOINT={OtelOtlp}",
    aspireOtlp,
    otelOtlp);

Console.WriteLine(
    $"[ConsumerWorker] OTLP endpoints: ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL={aspireOtlp ?? "<null>"} OTEL_EXPORTER_OTLP_ENDPOINT={otelOtlp ?? "<null>"}");

host.Run();
