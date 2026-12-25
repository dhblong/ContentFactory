using ContentFactory.Campaigns.Application;
using ContentFactory.Ai;
using ContentFactory.Campaigns.Infrastructure;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.Persistence.MariaDb;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Campaigns.IntegrationTests;

/// <summary>Runs without a database.</summary>
public sealed class CampaignsModuleRegistrationTests
{
    [Fact]
    public void Module_registers_service_repository_and_its_migration_scripts()
    {
        var configuration = new ConfigurationBuilder().Build();
        using var provider = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton(TimeProvider.System)
            .AddMariaDbPersistence()
            .AddCampaignsModule(configuration)
            .AddSingleton<IEnabledAiModels, NoAiModels>()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.NotNull(provider.GetRequiredService<ICampaignService>());
        Assert.NotNull(provider.GetRequiredService<ICampaignRepository>());
        var source = Assert.Single(provider.GetServices<MigrationScriptSource>());
        Assert.Equal(typeof(ContentFactory.Campaigns.Infrastructure.DependencyInjection).Assembly, source.Assembly);
    }

    [Fact]
    public void Infrastructure_assembly_embeds_the_mariadb_migration_scripts()
    {
        var scripts = typeof(ContentFactory.Campaigns.Infrastructure.DependencyInjection).Assembly.GetManifestResourceNames()
            .Where(n => n.EndsWith(".sql", StringComparison.Ordinal))
            .ToList();

        Assert.Contains(scripts, n => n.EndsWith("Scripts.MariaDb.0001_create_campaigns.sql", StringComparison.Ordinal));
    }
}
