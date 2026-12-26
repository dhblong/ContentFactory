namespace ContentFactory.Ai.Tests;

public sealed class AiJsonTimeoutTests
{
    private static readonly AiModelChoice Gemini = new("Gemini", AiKind.Gemini, "k", "flash", "", true);

    [Fact]
    public async Task An_ai_that_never_answers_becomes_an_error_instead_of_an_endless_wait()
    {
        var error = await Assert.ThrowsAsync<AiException>(() => AiJson.CallAsync<object>(
            [new SilentClient()], Gemini, "p", "{}", TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(50)));

        Assert.Contains("không trả lời kịp", error.Message);
    }

    private sealed class SilentClient : IAiJsonClient
    {
        public bool Supports(AiKind kind) => true;

        public async Task<string> GenerateJsonAsync<TReply>(AiModelChoice model, string prompt, string schema, CancellationToken ct)
            where TReply : class, new()
        {
            await Task.Delay(Timeout.Infinite, ct);
            return "";
        }
    }
}
