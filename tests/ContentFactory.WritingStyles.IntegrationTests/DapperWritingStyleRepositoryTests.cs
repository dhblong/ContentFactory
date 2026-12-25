using ContentFactory.Persistence.Abstractions;
using ContentFactory.Persistence.MariaDb;
using ContentFactory.WritingStyles.Application;
using ContentFactory.WritingStyles.Infrastructure;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.WritingStyles.IntegrationTests;

/// <summary>Uses the database in CF_TEST_MARIADB. The test wipes the writing style tables, so never point it at real data.</summary>
public sealed class DapperWritingStyleRepositoryTests
{
    private const string VariableName = "CF_TEST_MARIADB";
    private static readonly DateTime Now = new(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Styles_guides_and_samples_round_trip_and_delete_cascades()
    {
        var connectionString = Environment.GetEnvironmentVariable(VariableName);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"Set {VariableName} to a test database connection string to run MariaDB tests.");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"ConnectionStrings:{PersistenceConfiguration.ConnectionStringName}"] = connectionString })
            .Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddMariaDbPersistence().AddWritingStylesModule().BuildServiceProvider();
        var migrated = services.GetRequiredService<IDatabaseMigrator>().Migrate();
        Assert.True(migrated.IsSuccess, migrated.Error.Message);
        await using (var connection = await services.GetRequiredService<IDbConnectionFactory>().OpenConnectionAsync(_ct))
        {
            await connection.ExecuteAsync("DELETE FROM writing_styles");
        }

        var repository = services.GetRequiredService<IWritingStyleRepository>();
        var id = Guid.NewGuid();
        await repository.AddAsync(id, "Tư vấn", Now, _ct);
        var first = new SampleDto(Guid.NewGuid(), "Đèn", "Nội dung 💡", "https://a.vn", true, 2);
        await repository.AddSampleAsync(id, first, Now, _ct);
        await repository.AddSampleAsync(id, first with { Id = Guid.NewGuid(), Source = null }, Now.AddSeconds(1), _ct);

        Assert.True(await repository.SaveGuideAsync(id, StyleGuide.Empty with { Tone = "ấm áp" }, Now, _ct));
        Assert.True(await repository.SaveGuideAsync(id, StyleGuide.Empty with { Tone = "ấm áp" }, Now, _ct));
        Assert.True(await repository.UpdateSampleAsync(first.Id, new SampleInput("Mới", "abc", null), 1, Now, _ct));
        Assert.True(await repository.SetIncludedAsync(first.Id, false, _ct));
        Assert.False(await repository.RenameAsync(Guid.NewGuid(), "x", Now, _ct));

        var style = Assert.Single(await repository.ListAsync(_ct));
        Assert.Equal((id, "Tư vấn", "ấm áp", 2), (style.Id, style.Name, style.Guide.Tone, style.SampleCount));
        Assert.Equal(new SampleDto(first.Id, "Mới", "abc", null, false, 1), (await repository.ListSamplesAsync(id, _ct))[0]);

        await repository.DeleteAsync(id, _ct);
        Assert.Empty(await repository.ListSamplesAsync(id, _ct));
    }
}
