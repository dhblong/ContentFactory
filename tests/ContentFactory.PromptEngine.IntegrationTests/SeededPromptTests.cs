using ContentFactory.Persistence.Abstractions;
using ContentFactory.Persistence.MariaDb;
using ContentFactory.PromptEngine.Application;
using ContentFactory.PromptEngine.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.PromptEngine.IntegrationTests;

/// <summary>Ghép prompt từ đúng thư viện khối được cài trong cơ sở dữ liệu (CF_TEST_MARIADB).</summary>
public sealed class SeededPromptTests
{
    private const string VariableName = "CF_TEST_MARIADB";

    [Fact]
    public void Scripts_are_shipped_with_the_module() =>
        Assert.Equal(3, typeof(ContentFactory.PromptEngine.Infrastructure.DependencyInjection).Assembly.GetManifestResourceNames().Count(n => n.EndsWith(".sql", StringComparison.Ordinal)));

    [Fact]
    public async Task Seeded_library_builds_complete_prompts()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = Environment.GetEnvironmentVariable(VariableName);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"Set {VariableName} to a test database connection string to run MariaDB tests.");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"ConnectionStrings:{PersistenceConfiguration.ConnectionStringName}"] = connectionString })
            .Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddMariaDbPersistence().AddPromptEngineModule(configuration).BuildServiceProvider();
        var migrated = services.GetRequiredService<IDatabaseMigrator>().Migrate();
        Assert.True(migrated.IsSuccess, migrated.Error.Message);
        var builder = services.GetRequiredService<IArticlePromptBuilder>();
        var settings = new ArticlePromptSettings(ArticlePromptKind.Seo, "vi", "tăng khách ghé web", "vui vẻ", [new("Xưng hô", "xưng mình"), new("Mở bài", " "), new("Từ hay dùng", "ấm cúng\nnhỏ xinh")], 1, "s");
        var article = new ArticlePromptInput("Cách chọn đèn {{goal}}", "chọn đèn ngủ", ["đèn đẹp", "đèn rẻ"], ArticlePromptIntent.Compare, "người thuê nhà", 1_500, "nhắc bảo hành");

        var full = Assert.Single((await builder.BuildAsync(settings, [article], ct)).Value).FullText;
        TestContext.Current.TestOutputHelper?.WriteLine(full);

        foreach (var expected in new[]
        {
            "bài viết chuẩn SEO cho website", "tiếng Việt", "Cách chọn đèn {{goal}}", "Mục tiêu của chiến dịch: tăng khách ghé web", "Người đọc: người thuê nhà",
            "so sánh để chọn mua", "- Xưng hô: xưng mình", "- Từ hay dùng: \n  - ấm cúng\n  - nhỏ xinh", "ưu tiên hơn các mục trên: vui vẻ", "Từ khóa chính: chọn đèn ngủ",
            "- đèn đẹp\n- đèn rẻ", "khoảng 1500 từ", "[CẦN KIỂM TRA:", "nhắc bảo hành", "Meta description",
        })
        {
            Assert.Contains(expected, full);
        }

        Assert.DoesNotContain("Mở bài", full);
        Assert.DoesNotContain("Thông tin thật", full);
        var plain = Assert.Single((await builder.BuildAsync(settings, [article], ct)).Value);
        var withFacts = Assert.Single((await builder.BuildAsync(settings, [article with { Facts = "- Sản phẩm · Đèn {{goal}}: 450.000đ" }], ct)).Value);
        Assert.Equal(plain.System, withFacts.System);
        Assert.Contains("- Sản phẩm · Đèn {{goal}}: 450.000đ\n\nCách dùng thông tin thật:", withFacts.User.ReplaceLineEndings("\n"));
        Assert.StartsWith(plain.User[..plain.User.IndexOf("nhắc bảo hành", StringComparison.Ordinal)], withFacts.User);
        Assert.DoesNotContain("Hướng triển khai", full);
        Assert.DoesNotContain("{{#if", full);

        var bare = Assert.Single((await builder.BuildAsync(settings with { Goal = null, Tone = null, StyleRules = [], Kind = ArticlePromptKind.Social }, [new("đèn ngủ")], ct)).Value).FullText;
        foreach (var unexpected in new[] { "{{", "văn phong", "Từ khóa", "Độ dài", "Người đọc:", "Meta description" })
        {
            Assert.DoesNotContain(unexpected, bare);
        }

        var variants = (await builder.BuildAsync(settings with { Variants = 3 }, [article, article with { Title = "Bài khác" }], ct)).Value;
        Assert.Equal([(0, 0), (0, 1), (0, 2), (1, 0), (1, 1), (1, 2)], variants.Select(v => (v.Article, v.Variant)));
        Assert.Equal(6, variants.Select(v => v.FullText).Distinct().Count());
        Assert.Contains("- Góc tiếp cận: ", variants[0].User);
    }
}
