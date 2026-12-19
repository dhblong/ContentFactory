namespace ContentFactory.BuildingBlocks.Outbox;

public sealed record OutboxMessage(Guid Id, string Type, string Payload, DateTimeOffset OccurredAt, DateTimeOffset? ProcessedAt);
