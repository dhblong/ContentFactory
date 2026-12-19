using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Markup;

public static class DependencyInjection
{
    public static IServiceCollection AddMarkup(this IServiceCollection services) =>
        services.AddSingleton<IMarkupConverter, MarkupConverter>();
}
