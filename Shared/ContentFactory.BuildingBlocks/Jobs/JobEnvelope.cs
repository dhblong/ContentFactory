namespace ContentFactory.BuildingBlocks.Jobs;

public sealed record JobEnvelope(Guid Id, string Type, string Payload, string IdempotencyKey, DateTimeOffset CreatedAt);
