using System.IO;
using System.ComponentModel;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.Settings.Infrastructure;
using ContentFactory.Shell.Wpf;
using ContentFactory.Shell.Wpf.ViewModels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class CompositionRootTests
{
    private static readonly IConfiguration EmptyConfiguration = new ConfigurationBuilder().Build();

    [Fact]
    public void Container_is_valid_without_any_configuration()
    {
        using var provider = BuildProvider();

        var viewModel = provider.GetRequiredService<MainViewModel>();

        Assert.Equal("ContentFactory", viewModel.Title);
    }

    [Fact]
    public void Database_abstractions_are_resolvable_through_the_composition_root()
    {
        using var provider = BuildProvider();

        Assert.NotNull(provider.GetRequiredService<IDbConnectionFactory>());
        Assert.NotNull(provider.GetRequiredService<IDatabaseMigrator>());
        Assert.NotNull(provider.GetRequiredService<ContentFactory.Campaigns.Application.ICampaignService>());
        Assert.NotNull(provider.GetRequiredService<ContentFactory.Settings.Application.ISettingsService>());
        Assert.NotNull(provider.GetRequiredService<DatabaseSettingsViewModel>());
        Assert.NotNull(provider.GetRequiredService<ContentFactory.Settings.Application.IAiSettingsService>());
        Assert.NotNull(provider.GetRequiredService<AiSettingsViewModel>());
    }

    [Fact]
    public void Clock_is_the_system_time_provider()
    {
        using var provider = BuildProvider();

        Assert.Same(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public void Given_configuration_is_the_one_registered()
    {
        using var provider = BuildProvider();

        Assert.Same(EmptyConfiguration, provider.GetRequiredService<IConfiguration>());
    }

    [Fact]
    public void Appsettings_contains_no_secrets()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "appsettings.json"));

        Assert.DoesNotContain("ConnectionStrings", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ApiKey", text, StringComparison.OrdinalIgnoreCase);
    }

    private static ServiceProvider BuildProvider() =>
        new ServiceCollection()
            .AddContentFactory(EmptyConfiguration, new XmlSettingsFile(Path.Combine(Path.GetTempPath(), $"cf-missing-{Guid.NewGuid():N}", "config.xml")))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
}
