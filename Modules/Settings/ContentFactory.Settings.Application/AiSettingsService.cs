using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Application.Contracts;
using ContentFactory.Settings.Domain;

namespace ContentFactory.Settings.Application;

public sealed class AiSettingsService(IAiSettingsStore store, IAiModelCatalog catalog) : IAiSettingsService
{
    public IReadOnlyList<AiProviderDto> GetProviders() => store.Read();

    public async Task<Result<IReadOnlyList<string>>> TestAsync(AiProviderDto provider, CancellationToken cancellationToken)
    {
        var entry = ToConnectionTestDomain(provider);
        return entry.IsFailure
            ? Result.Failure<IReadOnlyList<string>>(entry.Error)
            : await catalog.ListModelsAsync(entry.Value, cancellationToken);
    }

    public Result Save(IReadOnlyList<AiProviderDto> providers)
    {
        var entries = new List<AiProvider>(providers.Count);
        foreach (var provider in providers)
        {
            var entry = ToDomain(provider);
            if (entry.IsFailure)
            {
                return entry;
            }

            entries.Add(entry.Value);
        }

        var list = AiProviderList.Create(entries);
        return list.IsFailure ? list : store.Save(list.Value);
    }

    public static AiProviderDto ToDto(AiProvider provider) => new(
        provider.Name,
        Enum.Parse<AiProviderKind>(provider.Type.ToString()),
        provider.ApiKey,
        provider.Model,
        provider.BaseUrl,
        provider.Enabled,
        provider.IsDefault,
        provider.InputPrice,
        provider.OutputPrice);

    private static Result<AiProvider> ToDomain(AiProviderDto dto) => AiProvider.Create(
        dto.Name,
        Enum.Parse<AiProviderType>(dto.Kind.ToString()),
        dto.ApiKey,
        dto.Model,
        dto.BaseUrl,
        dto.Enabled,
        dto.IsDefault,
        dto.InputPrice,
        dto.OutputPrice);

    private static Result<AiProvider> ToConnectionTestDomain(AiProviderDto dto) => AiProvider.CreateForConnectionTest(
        dto.Name,
        Enum.Parse<AiProviderType>(dto.Kind.ToString()),
        dto.ApiKey,
        dto.BaseUrl);
}
