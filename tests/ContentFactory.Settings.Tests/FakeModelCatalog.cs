using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Domain;

namespace ContentFactory.Settings.Tests;

internal sealed class FakeModelCatalog : IAiModelCatalog
{
    public List<AiProvider> Calls { get; } = [];

    public Result<IReadOnlyList<string>> Next { get; set; } = Result.Success<IReadOnlyList<string>>(["m1", "m2"]);

    public Task<Result<IReadOnlyList<string>>> ListModelsAsync(AiProvider provider, CancellationToken cancellationToken)
    {
        Calls.Add(provider);
        return Task.FromResult(Next);
    }
}
