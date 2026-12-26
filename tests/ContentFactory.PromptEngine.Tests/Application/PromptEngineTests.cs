using ContentFactory.BuildingBlocks.Hashing;
using ContentFactory.PromptEngine.Application;
using ContentFactory.PromptEngine.Domain;

namespace ContentFactory.PromptEngine.Tests.Application;

public sealed class PromptEngineTests
{
    private static readonly HashSet<PromptContentType> Seo = [PromptContentType.Seo];

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(5, 5, 4, 3)]
    [InlineData(20, 5, 4, 3)]
    [InlineData(20, 5, 4)]
    [InlineData(5, 4, 4, 4)]
    [InlineData(20, 4, 4, 4)]
    [InlineData(4, 2, 2)]
    [InlineData(20, 6, 4, 3)]
    public void Every_variant_is_a_different_combination_and_values_are_spread_evenly(int variants, params int[] sizes)
    {
        var axes = sizes.Select((size, i) => Axis($"T{i}", [.. Enumerable.Range(0, size).Select(v => $"{i}.{v}")])).ToArray();

        foreach (var topic in Enumerable.Range(0, 30).Select(i => $"đèn {i}"))
        {
            var plan = Plan(axes, variants, topic);

            Assert.Equal(variants, plan.Select(p => string.Join('|', p.Values)).Distinct().Count());
            Assert.All(axes, a =>
            {
                var uses = a.Values.Select(v => plan.Count(p => p[a.Name] == v)).ToList();
                Assert.InRange(uses.Max() - uses.Min(), 0, 2);
            });
            Assert.Equal(plan.SelectMany(p => p.Values), Plan(axes, variants, topic).SelectMany(p => p.Values));
        }
    }

    [Fact]
    public void More_variants_than_combinations_still_gives_every_variant()
    {
        var plan = Plan([Axis("Góc", "A", "B")], 5, "đèn");

        Assert.Equal((5, 2), (plan.Count, plan.Select(p => p["Góc"]).Distinct().Count()));
    }

    [Fact]
    public async Task Topic_is_data_and_empty_conditions_disappear()
    {
        var library = new MemoryLibrary(
            Block(PromptSlot.Role, "Viết bằng {{language}} về {{topic}}."),
            Block(PromptSlot.Task, "{{#if:goal}}Mục tiêu: {{goal}}{{/if:goal}}{{#if:lsi}}Liên quan:\n{{lsi}}{{/if:lsi}}"));

        var prompt = Assert.Single(await BuildAsync(library, new("đèn {{goal}}") { Lsi = ["đèn {{topic}}", "gỗ"] }));

        Assert.Equal(("Viết bằng tiếng Việt về đèn {{goal}}.", "Liên quan:\n- đèn {{topic}}\n- gỗ"), (prompt.System, prompt.User));
    }

    [Fact]
    public async Task Variant_count_is_checked()
    {
        var result = await Builder(new MemoryLibrary()).BuildAsync(Settings(0), [new("đèn")], _ct);

        Assert.Equal("PromptEngine.InvalidVariantCount", result.Error.Code);
    }

    [Fact]
    public async Task Axes_are_used_only_when_there_are_several_variants()
    {
        var library = Library();

        var prompts = await BuildAsync(library, new("đèn"), 3);
        Assert.Equal(3, prompts.Select(p => p.User).Distinct().Count());
        Assert.Contains("- Góc tiếp cận: ", prompts[0].User);
        Assert.Equal("Vai trò\n\nGiọng", prompts[0].System);

        // Một biến thể thì không ép góc tiếp cận: kiểu bài đã do intent quyết định.
        Assert.Equal("Viết đèn", Assert.Single(await BuildAsync(library, new("đèn"))).User);
    }

    [Fact]
    public async Task Draft_replaces_the_saved_part_without_saving_anything()
    {
        var library = Library();
        var task = library.Blocks[2];

        var prompt = Assert.Single(await BuildAsync(library, new("đèn"), 1, new PromptDraft(task.Id, "Bản nháp\r\nvề {{topic}}")));
        var variants = await BuildAsync(library, new("đèn"), 2, new PromptDraft(library.Axes[0].Id, "X\r\nY\r\n"));

        Assert.Equal("Bản nháp\nvề đèn", prompt.User);
        Assert.Equal(["Viết đèn\n- Góc tiếp cận: X", "Viết đèn\n- Góc tiếp cận: Y"], variants.Select(v => v.User).Order());
        Assert.Null(library.Blocks[2].CustomContent);
        Assert.Null(library.Axes[0].CustomValues);
    }

    [Fact]
    public async Task Parts_are_listed_in_prompt_order_with_variations_last()
    {
        var library = Library();
        var parts = await new PromptTemplateService(library).ListAsync(_ct);

        Assert.Equal(["Vai trò", "Văn phong", "Nhiệm vụ", "Góc tiếp cận"], parts.Select(p => p.Name));
        Assert.Equal((true, "A\nB\nC", false), (parts[3].IsVariation, parts[3].Text, parts[3].IsCustom));
        Assert.Equal([ArticlePromptKind.Seo], parts[0].Kinds);
    }

    [Theory]
    [InlineData("   ", "không được để trống")]
    [InlineData("Viết\nvề {{topci}}", "Dòng 2: không có biến {{topci}}")]
    [InlineData("{{ topic }}", "không có biến {{ topic }}")]
    [InlineData("{{Topic}}", "không có biến {{Topic}}")]
    [InlineData("a {{topic b", "Dòng 1: dấu ngoặc {{ }} chưa đủ cặp")]
    [InlineData("a topic}} b", "chưa đủ cặp")]
    [InlineData("{{{topic}}}", "chưa đủ cặp")]
    [InlineData("{{#if:goal}}x", "{{#if:goal}} chưa đóng")]
    [InlineData("x{{/if:goal}}", "không có phần mở")]
    [InlineData("{{#if:goal}}x{{/if:tone}}", "không có phần mở")]
    [InlineData("{{#if:goal}}{{#if:tone}}x{{/if:tone}}{{/if:goal}}", "bên trong điều kiện {{#if:goal}}")]
    [InlineData("{{#if:gia}}x{{/if:gia}}", "không có biến")]
    public async Task Broken_templates_are_refused_with_the_reason(string text, string reason)
    {
        var library = Library();
        var service = new PromptTemplateService(library);
        var task = (await service.ListAsync(_ct))[2];

        Assert.Contains(reason, service.Check(task, text));
        Assert.True((await service.SaveAsync(task, text, _ct)).IsFailure);
        Assert.Null(library.Blocks[2].CustomContent);
    }

    [Fact]
    public async Task Facts_stay_where_the_reviewer_can_see_them_and_format_is_locked()
    {
        var service = new PromptTemplateService(new MemoryLibrary(Block(PromptSlot.Role, "a"), Block(PromptSlot.Constraints, "b"), Block(PromptSlot.OutputFormat, "c")));
        var parts = await service.ListAsync(_ct);

        Assert.Contains("Nhiệm vụ hoặc Yêu cầu", service.Check(parts[0], "{{facts}}"));
        Assert.Null(service.Check(parts[1], "{{facts}}"));
        Assert.DoesNotContain(service.Variables(parts[0]), v => v.Name == "facts");
        Assert.Contains(service.Variables(parts[1]), v => v.Name == "facts");
        Assert.True(parts[2].IsLocked);
        Assert.NotNull(service.Check(parts[2], "d"));
        Assert.Empty(service.Variables(parts[2]));
    }

    [Fact]
    public async Task Every_snippet_can_be_inserted_as_is()
    {
        var service = new PromptTemplateService(Library());
        var task = (await service.ListAsync(_ct))[2];

        Assert.All(service.Variables(task), v => Assert.Null(service.Check(task, v.Snippet)));
        Assert.Null(service.Check(task, string.Join('\n', service.Variables(task).Select(v => v.Snippet))));
        Assert.Equal(16, service.Variables(task).Count);
    }

    [Theory]
    [InlineData("chỉ một", "ít nhất 2 giá trị")]
    [InlineData("a\n\nA", "bị lặp lại")]
    public async Task Bad_variation_values_are_refused(string text, string reason)
    {
        var service = new PromptTemplateService(Library());

        Assert.Contains(reason, service.Check((await service.ListAsync(_ct))[3], text));
    }

    [Fact]
    public async Task Too_long_text_is_refused()
    {
        var service = new PromptTemplateService(Library());
        var task = (await service.ListAsync(_ct))[2];

        Assert.Null(service.Check(task, new string('a', 10_000)));
        Assert.Contains("tối đa 10000", service.Check(task, new string('a', 10_001)));
    }

    [Fact]
    public async Task Losses_name_what_the_default_had()
    {
        var service = new PromptTemplateService(Library());
        var task = (await service.ListAsync(_ct))[2];

        Assert.Equal(["Tiêu đề bài", "Hướng biến thể"], service.Losses(task, "Viết"));
        Assert.Empty(service.Losses(task, task.Text));
    }

    [Fact]
    public async Task Saving_the_default_text_goes_back_to_the_default()
    {
        var library = Library();
        var service = new PromptTemplateService(library);

        var task = (await service.ListAsync(_ct))[2];
        Assert.True((await service.SaveAsync(task, "Mới\r\n{{topic}}\r\n", _ct)).IsSuccess);
        Assert.Equal("Mới\n{{topic}}", library.Blocks[2].CustomContent);
        task = (await service.ListAsync(_ct))[2];
        Assert.True(task.IsCustom);
        await service.SaveAsync(task, task.DefaultText.ReplaceLineEndings("\r\n"), _ct);
        Assert.Null(library.Blocks[2].CustomContent);

        var axis = (await service.ListAsync(_ct))[3];
        await service.SaveAsync(axis, " X \r\n\r\nY", _ct);
        Assert.Equal(["X", "Y"], library.Axes[0].CustomValues!);
        await service.SaveAsync(axis, "A\nB\nC\n", _ct);
        Assert.Null(library.Axes[0].CustomValues);
    }

    private static IReadOnlyList<IReadOnlyDictionary<string, string>> Plan(VariationAxis[] axes, int variants, string topic) =>
        new BalancedRoundRobinStrategy(new Sha256ContentHasher()).Plan(axes, variants, topic, PromptContentType.Seo, "s");

    private static VariationAxis Axis(string name, params string[] values) => new(Guid.NewGuid(), name, values, Seo);

    private static PromptBlock Block(PromptSlot slot, string content) => new(Guid.NewGuid(), slot, content, Seo);

    private static MemoryLibrary Library() =>
        new(Block(PromptSlot.Role, "Vai trò"), Block(PromptSlot.Tone, "Giọng"), Block(PromptSlot.Task, "Viết {{topic}}\n{{variation}}"))
        {
            Axes = [Axis("Góc tiếp cận", "A", "B", "C")],
        };

    private static ArticlePromptSettings Settings(int variants) => new(ArticlePromptKind.Seo, "vi", null, null, [], variants, "s");

    private static ArticlePromptBuilder Builder(MemoryLibrary library) =>
        new(new PromptEngineService(library, new BalancedRoundRobinStrategy(new Sha256ContentHasher()), new PromptCompiler()));

    private async Task<IReadOnlyList<ArticlePrompt>> BuildAsync(MemoryLibrary library, ArticlePromptInput article, int variants = 1, PromptDraft? draft = null) =>
        (await Builder(library).BuildAsync(Settings(variants), [article], _ct, draft)).Value;

    private sealed class MemoryLibrary(params PromptBlock[] blocks) : IPromptLibrary
    {
        public List<PromptBlock> Blocks { get; } = [.. blocks];

        public List<VariationAxis> Axes { get; init; } = [];

        public Task<PromptRecipe?> GetRecipeAsync(PromptContentType contentType, CancellationToken ct) => Task.FromResult<PromptRecipe?>(
            new(Guid.NewGuid(), contentType, [.. Blocks.Select(b => new PromptRecipeSlot(b.Slot, true, new HashSet<Guid>()))], 1));

        public Task<IReadOnlyList<PromptBlock>> ListBlocksAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<PromptBlock>>([.. Blocks]);

        public Task<IReadOnlyList<VariationAxis>> ListAxesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<VariationAxis>>([.. Axes]);

        public Task SaveBlockAsync(Guid id, string? content, CancellationToken ct)
        {
            var i = Blocks.FindIndex(b => b.Id == id);
            Blocks[i] = Blocks[i] with { CustomContent = content };
            return Task.CompletedTask;
        }

        public Task SaveAxisAsync(Guid id, IReadOnlyList<string>? values, CancellationToken ct)
        {
            var i = Axes.FindIndex(a => a.Id == id);
            Axes[i] = Axes[i] with { CustomValues = values };
            return Task.CompletedTask;
        }
    }
}
