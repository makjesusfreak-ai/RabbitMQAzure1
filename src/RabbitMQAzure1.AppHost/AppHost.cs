var builder = DistributedApplication.CreateBuilder(args);

var rabbitmq = builder.AddRabbitMQ("rabbitmq")
    .WithManagementPlugin();

// Ensure services can find the Aspire Dashboard OTLP endpoint regardless of which env var name they use.
var dashboardOtlpEndpoint = Environment.GetEnvironmentVariable("ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL");

var producer = builder.AddProject<Projects.RabbitMQAzure1_ProducerApi>("producerapi")
    .WithReference(rabbitmq);

var consumer = builder.AddProject<Projects.RabbitMQAzure1_ConsumerWorker>("consumerworker")
    .WithReference(rabbitmq);

if (!string.IsNullOrWhiteSpace(dashboardOtlpEndpoint))
{
    producer
        .WithEnvironment("ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL", dashboardOtlpEndpoint)
        .WithEnvironment("OTEL_EXPORTER_OTLP_ENDPOINT", dashboardOtlpEndpoint);

    consumer
        .WithEnvironment("ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL", dashboardOtlpEndpoint)
        .WithEnvironment("OTEL_EXPORTER_OTLP_ENDPOINT", dashboardOtlpEndpoint);
}

builder.Build().Run();
