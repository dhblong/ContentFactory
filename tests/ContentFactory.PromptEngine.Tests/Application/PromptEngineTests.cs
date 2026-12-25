using ContentFactory.BuildingBlocks.Hashing;
using ContentFactory.PromptEngine.Application;
using ContentFactory.PromptEngine.Domain;

namespace ContentFactory.PromptEngine.Tests.Application;

public sealed class PromptEngineTests
{
    [Fact]
    public void Balanced_strategy_distributes_values_across_variants()
    {
        var strategy = new BalancedRoundRobinStrategy(new Sha256ContentHasher());
        var axes = new[]
        {
            new VariationAxis(Guid.NewGuid(), "Góc", [new VariationValue("A"), new VariationValue("B")]),
            new VariationAxis(Guid.NewGuid(), "Mở bài", [new VariationValue("1"), new VariationValue("2")]),
        };

        var result = strategy.Plan(axes, 4, "đèn trang trí", PromptContentType.Seo, "fixed");

        Assert.Equal(4, result.Count);
        Assert.Equal(2, result.Select(x => x["Góc"]).Distinct().Count());
        Assert.Equal(2, result.Select(x => x["Mở bài"]).Distinct().Count());
    }

    [Fact]
    public void Compiler_replaces_variables_and_keeps_topic_as_data()
    {
        var hasher = new Sha256ContentHasher();
        var compiler = new PromptCompiler(hasher);
        var roleId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        var recipe = new PromptRecipe(
            Guid.NewGuid(),
            PromptContentType.Seo,
            [
                new PromptRecipeSlot(PromptSlot.Role, true, new HashSet<Guid>()),
                new PromptRecipeSlot(PromptSlot.Task, true, new HashSet<Guid>()),
            ],
            1);
        var blocks = new PromptBlock[]
        {
            PromptBlock.Rehydrate(roleId, PromptSlot.Role, "Viết bằng {{language}} về {{topic}}.", [PromptContentType.Seo], 1),
            PromptBlock.Rehydrate(taskId, PromptSlot.Task, "Mục tiêu: {{goal}}", [PromptContentType.Seo], 1),
        };
        var blockIds = new Dictionary<PromptSlot, Guid>
        {
            [PromptSlot.Role] = roleId,
            [PromptSlot.Task] = taskId,
        };

        var result = compiler.Compile(
            new PromptContext("đèn {{gỗ}}", PromptContentType.Seo, "vi", "bán hàng", "tự nhiên"),
            recipe,
            blocks,
            new Dictionary<string, string> { ["góc"] = "hướng dẫn" },
            blockIds,
            "fixed");

        Assert.True(result.IsSuccess);
        Assert.Contains("đèn {{gỗ}}", result.Value.System);
        Assert.Contains("bán hàng", result.Value.User);
        Assert.False(string.IsNullOrEmpty(result.Value.Fingerprint));
        Assert.True(result.Value.EstimatedTokens > 0);
    }

    [Fact]
    public async Task Service_requires_recipe_and_variant_count()
    {
        var library = new FakeLibrary(null);
        var service = new PromptEngineService(
            library,
            new BalancedRoundRobinStrategy(new Sha256ContentHasher()),
            new PromptCompiler(new Sha256ContentHasher()));

        var result = await service.CompileAsync(
            new PromptContext("đèn", PromptContentType.Seo, "vi", null, null),
            0,
            "seed",
            TestContext.Current.CancellationToken);

        Assert.True(result.IsFailure);
        Assert.Equal("PromptEngine.InvalidVariantCount", result.Error.Code);
    }

    [Fact]
    public void Strategy_works_for_every_topic()
    {
        var strategy = new BalancedRoundRobinStrategy(new Sha256ContentHasher());
        VariationAxis[] axes = [new(Guid.NewGuid(), "Góc", [new("A"), new("B"), new("C")])];

        Assert.All(Enumerable.Range(0, 50), i => Assert.Equal(3, strategy.Plan(axes, 3, $"chủ đề {i}", PromptContentType.Seo, "s").Select(v => v["Góc"]).Distinct().Count()));
    }

    [Fact]
    public async Task Variants_give_different_prompts_and_fingerprints()
    {
        var recipe = new PromptRecipe(Guid.NewGuid(), PromptContentType.Seo, [new(PromptSlot.Role, true, new HashSet<Guid>()), new(PromptSlot.Tone, false, new HashSet<Guid>()), new(PromptSlot.Task, true, new HashSet<Guid>())], 1);
        PromptBlock[] blocks =
        [
            PromptBlock.Create(PromptSlot.Role, "Vai trò", [PromptContentType.Seo]).Value,
            PromptBlock.Create(PromptSlot.Tone, "Giọng", [PromptContentType.Seo]).Value,
            PromptBlock.Create(PromptSlot.Task, "Viết {{topic}}\n{{variation}}", [PromptContentType.Seo]).Value,
        ];
        VariationAxis[] axes = [new(Guid.NewGuid(), "Góc tiếp cận", [new("A"), new("B"), new("C")])];
        var service = new PromptEngineService(new FakeLibrary(recipe, blocks, axes), new BalancedRoundRobinStrategy(new Sha256ContentHasher()), new PromptCompiler(new Sha256ContentHasher()));

        for (var i = 0; i < 20; i++)
        {
            var prompts = (await service.CompileAsync(new PromptContext($"đèn {i}", PromptContentType.Seo, "vi", null, null), 3, "s", TestContext.Current.CancellationToken)).Value;
            Assert.Equal(3, prompts.Select(p => p.User).Distinct().Count());
            Assert.Equal(3, prompts.Select(p => p.Fingerprint).Distinct().Count());
            Assert.Contains("- Góc tiếp cận: ", prompts[0].User);
            Assert.Equal("Vai trò\n\nGiọng", prompts[0].System);
        }

        // Một biến thể thì không ép góc tiếp cận: kiểu bài đã do intent quyết định.
        Assert.Equal("Viết đèn", Assert.Single((await service.CompileAsync(new PromptContext("đèn", PromptContentType.Seo, "vi", null, null), 1, "s", TestContext.Current.CancellationToken)).Value).User);
    }

    private sealed class FakeLibrary(PromptRecipe? recipe, PromptBlock[]? blocks = null, VariationAxis[]? axes = null) : IPromptLibrary
    {
        public Task<PromptRecipe?> GetRecipeAsync(PromptContentType contentType, CancellationToken ct) =>
            Task.FromResult(recipe);

        public Task<IReadOnlyList<PromptBlock>> GetBlocksAsync(PromptContentType contentType, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<PromptBlock>>(blocks ?? []);

        public Task<IReadOnlyList<VariationAxis>> GetAxesAsync(PromptContentType contentType, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<VariationAxis>>(axes ?? []);
    }
}
