namespace RabbitMQAzure1.Contracts;

public record OrderSubmitted(Guid OrderId, DateTimeOffset SubmittedAt);
