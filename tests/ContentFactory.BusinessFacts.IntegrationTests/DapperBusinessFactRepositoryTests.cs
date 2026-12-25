using ContentFactory.BusinessFacts.Application;
using ContentFactory.BusinessFacts.Infrastructure;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.Persistence.MariaDb;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.BusinessFacts.IntegrationTests;

/// <summary>Uses the database in CF_TEST_MARIADB. The test wipes the business fact tables, so never point it at real data.</summary>
public sealed class DapperBusinessFactRepositoryTests
{
    private const string VariableName = "CF_TEST_MARIADB";
    private static readonly DateTime Now = new(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Profiles_and_facts_round_trip_in_order_and_delete_cascades()
    {
        var connectionString = Environment.GetEnvironmentVariable(VariableName);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"Set {VariableName} to a test database connection string to run MariaDB tests.");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"ConnectionStrings:{PersistenceConfiguration.ConnectionStringName}"] = connectionString })
            .Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddMariaDbPersistence().AddBusinessFactsModule().BuildServiceProvider();
        var migrated = services.GetRequiredService<IDatabaseMigrator>().Migrate();
        Assert.True(migrated.IsSuccess, migrated.Error.Message);
        await using (var connection = await services.GetRequiredService<IDbConnectionFactory>().OpenConnectionAsync(_ct))
        {
            await connection.ExecuteAsync("DELETE FROM business_profiles");
        }

        var repository = services.GetRequiredService<IBusinessFactRepository>();
        var id = Guid.NewGuid();
        await repository.AddAsync(id, "F20 💡", Now, _ct);
        var facts = Enumerable.Range(1, 5)
            .Select(i => new FactDto(Guid.NewGuid(), new FactInput(FactKind.Question, $"Mục {i}", "Giá 1đ\n🙂", "đèn ngủ", i == 1 ? "https://f20.vn" : null, i == 1 ? new DateOnly(2027, 3, 31) : null)))
            .ToList();
        foreach (var fact in facts)
        {
            await repository.AddFactAsync(id, fact, Now, _ct);
        }

        Assert.Equal(facts, await repository.ListFactsAsync(id, _ct));

        var changed = facts[1] with { Data = new FactInput(FactKind.Policy, "Mới", "abc", "", null, new DateOnly(2028, 2, 29), false) };
        Assert.True(await repository.UpdateFactAsync(changed, Now, _ct));
        Assert.False(await repository.UpdateFactAsync(changed with { Id = Guid.NewGuid() }, Now, _ct));
        await repository.DeleteFactAsync(facts[0].Id, _ct);
        Assert.Equal(changed, (await repository.ListFactsAsync(id, _ct))[0]);

        Assert.True(await repository.SaveInfoAsync(id, BusinessInfo.Empty with { Brand = "F20" }, Now, _ct));
        Assert.True(await repository.RenameAsync(id, "Khác", Now, _ct));
        var profile = Assert.Single(await repository.ListAsync(_ct));
        Assert.Equal((id, "Khác", "F20", 4), (profile.Id, profile.Name, profile.Info.Brand, profile.FactCount));

        await repository.DeleteAsync(id, _ct);
        Assert.Empty(await repository.ListFactsAsync(id, _ct));
    }
}
