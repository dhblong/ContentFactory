using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Infrastructure.Lsi;

namespace ContentFactory.Keywords.Tests.Infrastructure;

public sealed class LsiGeneratorTests
{
    private static readonly AiModelChoice Gemini = new("Gemini", AiKind.Gemini, "g-key", "gemini-3-flash", "", true);
    private static readonly AiModelChoice Claude = new("Claude", AiKind.Claude, "c-key", "claude-opus-5-5", "", false);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Generate_filters_main_keyword_variants_dedupes_and_caps_30()
    {
        var items = new List<string> { "đèn ngủ gỗ giá rẻ", "Gỗ óc chó", "gỗ  óc chó", "ánh sáng vàng", "", new string('x', 81) };
        items.AddRange(Enumerable.Range(1, 40).Select(i => $"cụm số {i}"));
        var client = new FakeJsonClient(AiKind.Gemini, System.Text.Json.JsonSerializer.Serialize(new { lsi = items }));
        var generator = new LsiGenerator([client]);

        var result = await generator.GenerateAsync("Đèn ngủ gỗ", Gemini, _ct);

        Assert.Equal(30, result.Count);
        Assert.Equal("Gỗ óc chó", result[0]);
        Assert.Equal("ánh sáng vàng", result[1]);
        Assert.DoesNotContain(result, r => r.Contains("đèn ngủ gỗ", StringComparison.OrdinalIgnoreCase));
        Assert.Single(result, r => r.Equals("gỗ óc chó", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_client_timeout_is_reported_in_vietnamese()
    {
        var generator = new LsiGenerator([new FakeJsonClient(AiKind.Gemini, new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout", new TimeoutException()))]);

        var error = await Assert.ThrowsAsync<KeywordSourceException>(() => generator.GenerateAsync("đèn ngủ", Gemini, _ct));

        Assert.Equal("Gemini không trả lời kịp. Hãy thử lại hoặc chọn AI khác.", error.Message);
    }

    [Fact]
    public async Task Generate_routes_to_client_supporting_kind()
    {
        var gemini = new FakeJsonClient(AiKind.Gemini, """{"lsi":["từ gemini"]}""");
        var claude = new FakeJsonClient(AiKind.Claude, """{"lsi":["từ claude"]}""");
        var generator = new LsiGenerator([gemini, claude]);

        var result = await generator.GenerateAsync("đèn ngủ", Claude, _ct);

        Assert.Equal(["từ claude"], result);
        Assert.Equal(0, gemini.Calls);
        Assert.Equal(1, claude.Calls);
        Assert.Contains("đèn ngủ", claude.LastPrompt);
    }

    [Theory]
    [InlineData("không phải json")]
    [InlineData("""{"lsi":[]}""")]
    [InlineData("""{"khac":["a"]}""")]
    [InlineData("""{"lsi":"chuỗi"}""")]
    public async Task Generate_with_malformed_json_throws_and_returns_nothing(string reply)
    {
        var generator = new LsiGenerator([new FakeJsonClient(AiKind.Gemini, reply)]);

        var error = await Assert.ThrowsAsync<KeywordSourceException>(() => generator.GenerateAsync("đèn ngủ", Gemini, _ct));

        Assert.Equal("Gemini không trả về danh sách LSI hợp lệ. Hãy thử lại hoặc chọn AI khác.", error.Message);
    }

    [Fact]
    public async Task Generate_accepts_json_wrapped_in_markdown_fence()
    {
        var generator = new LsiGenerator([new FakeJsonClient(AiKind.Gemini, "```json\n{\"lsi\":[\"gỗ óc chó\"]}\n```")]);

        Assert.Equal(["gỗ óc chó"], await generator.GenerateAsync("đèn ngủ", Gemini, _ct));
    }

    [Fact]
    public async Task Generate_accepts_text_around_the_json()
    {
        var generator = new LsiGenerator([new FakeJsonClient(AiKind.Gemini, "<think>nghĩ</think>Đây là kết quả: {\"lsi\":[\"gỗ óc chó\"]} Chúc vui!")]);

        Assert.Equal(["gỗ óc chó"], await generator.GenerateAsync("đèn ngủ", Gemini, _ct));
    }

    [Fact]
    public async Task Generate_wraps_client_failure_with_provider_name()
    {
        var generator = new LsiGenerator([new FakeJsonClient(AiKind.Gemini, new HttpRequestException("network down"))]);

        var error = await Assert.ThrowsAsync<KeywordSourceException>(() => generator.GenerateAsync("đèn ngủ", Gemini, _ct));

        Assert.Equal("Gemini lỗi: network down", error.Message);
    }

    [Fact]
    public async Task Generate_without_client_for_kind_throws()
    {
        var generator = new LsiGenerator([new FakeJsonClient(AiKind.Gemini, "{}")]);

        await Assert.ThrowsAsync<KeywordSourceException>(() => generator.GenerateAsync("đèn ngủ", Claude, _ct));
    }

    [Theory]
    [InlineData(AiKind.OpenAI, true)]
    [InlineData(AiKind.DeepSeek, true)]
    [InlineData(AiKind.OpenAICompatible, true)]
    [InlineData(AiKind.Gemini, false)]
    [InlineData(AiKind.Claude, false)]
    public void Prompt_mentions_json_only_for_openai_family(AiKind kind, bool mentionsJson)
    {
        var prompt = LsiPrompt.Build("đèn ngủ gỗ", kind);

        Assert.Contains("\"đèn ngủ gỗ\"", prompt);
        Assert.Equal(mentionsJson, prompt.Contains("JSON", StringComparison.Ordinal));
    }
}
