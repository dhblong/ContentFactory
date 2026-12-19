namespace ContentFactory.BuildingBlocks.Jobs;

public interface IJobQueue
{
    ValueTask EnqueueAsync(JobEnvelope job, CancellationToken cancellationToken);
}
