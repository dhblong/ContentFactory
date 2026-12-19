using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Persistence.Abstractions;

namespace ContentFactory.Shell.Wpf.Tests;

/// <summary>Returns queued results in order; optionally blocks until released to imitate a slow database.</summary>
internal sealed class ScriptedMigrator(params Result[] results) : IDatabaseMigrator
{
    public static readonly Result NotConfigured = Result.Failure(new Error(PersistenceErrors.NotConfiguredCode, "Chưa cấu hình cơ sở dữ liệu."));

    private readonly Queue<Result> _results = new(results);

    public ManualResetEventSlim Gate { get; } = new(initialState: true);

    public int Calls { get; private set; }

    public Result Migrate()
    {
        Calls++;
        Gate.Wait(TimeSpan.FromSeconds(10));
        return _results.Count > 1 ? _results.Dequeue() : _results.Peek();
    }
}
