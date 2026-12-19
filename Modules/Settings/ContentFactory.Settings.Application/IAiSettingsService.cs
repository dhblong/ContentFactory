using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Application.Contracts;

namespace ContentFactory.Settings.Application;

public interface IAiSettingsService
{
    IReadOnlyList<AiProviderDto> GetProviders();

    /// <summary>Validates one entry and lists the models its key can use; nothing is saved.</summary>
    Task<Result<IReadOnlyList<string>>> TestAsync(AiProviderDto provider, CancellationToken cancellationToken);

    /// <summary>Replaces the whole list after validating every entry and the list rules.</summary>
    Result Save(IReadOnlyList<AiProviderDto> providers);
}

public interface IAiSettingsStore
{
    /// <summary>Stored entries as-is (hand edits may be incomplete); entries of unknown type are skipped.</summary>
    IReadOnlyList<AiProviderDto> Read();

    Result Save(ContentFactory.Settings.Domain.AiProviderList providers);
}

public interface IAiModelCatalog
{
    Task<Result<IReadOnlyList<string>>> ListModelsAsync(ContentFactory.Settings.Domain.AiProvider provider, CancellationToken cancellationToken);
}
