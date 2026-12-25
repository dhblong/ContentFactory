using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Application.Contracts;

namespace ContentFactory.Shell.Wpf.Tests;

internal sealed class FakeAiSettingsService : IAiSettingsService
{
    public List<AiProviderDto> Stored { get; set; } = [];

    public List<AiProviderDto> Tested { get; } = [];

    public List<IReadOnlyList<AiProviderDto>> Saves { get; } = [];

    public Result<IReadOnlyList<string>> TestResult { get; set; } = Result.Success<IReadOnlyList<string>>(["m-1", "m-2"]);

    public Exception? TestException { get; set; }

    public Result SaveResult { get; set; } = Result.Success();

    public IReadOnlyList<AiProviderDto> GetProviders() => Stored;

    public Task<Result<IReadOnlyList<string>>> TestAsync(AiProviderDto provider, CancellationToken cancellationToken)
    {
        Tested.Add(provider);
        if (TestException is not null)
        {
            return Task.FromException<Result<IReadOnlyList<string>>>(TestException);
        }

        return Task.FromResult(TestResult);
    }

    public Result Save(IReadOnlyList<AiProviderDto> providers)
    {
        Saves.Add(providers);
        return SaveResult;
    }
}
