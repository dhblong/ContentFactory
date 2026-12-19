using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Settings.Domain;

/// <summary>All configured AI providers: unique names and exactly one enabled default when any is enabled.</summary>
public sealed class AiProviderList
{
    private AiProviderList(IReadOnlyList<AiProvider> items) => Items = items;

    public IReadOnlyList<AiProvider> Items { get; }

    public static Result<AiProviderList> Create(IEnumerable<AiProvider> providers)
    {
        var items = providers.ToList();

        var duplicate = items.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            return Result.Failure<AiProviderList>(AiSettingsErrors.DuplicateName(duplicate.Key));
        }

        var defaults = items.Count(p => p.IsDefault);
        if (defaults > 1)
        {
            return Result.Failure<AiProviderList>(AiSettingsErrors.MultipleDefaults);
        }

        if (defaults == 0 && items.Any(p => p.Enabled))
        {
            return Result.Failure<AiProviderList>(AiSettingsErrors.DefaultRequired);
        }

        return Result.Success(new AiProviderList(items));
    }
}
