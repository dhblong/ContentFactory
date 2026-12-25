using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Infrastructure.Lsi;

namespace ContentFactory.Keywords.Tests.Infrastructure;

internal sealed class FakeJsonClient : IAiJsonClient
{
    private readonly AiKind _kind;
    private readonly string? _reply;
    private readonly Exception? _error;

    public FakeJsonClient(AiKind kind, string reply) => (_kind, _reply) = (kind, reply);

    public FakeJsonClient(AiKind kind, Exception error) => (_kind, _error) = (kind, error);

    public int Calls { get; private set; }

    public Type? LastReply { get; private set; }

    public string LastPrompt { get; private set; } = "";

    public bool Supports(AiKind kind) => kind == _kind;

    public Task<string> GenerateJsonAsync<TReply>(AiModelChoice model, string prompt, string schema, CancellationToken ct)
        where TReply : class, new()
    {
        Calls++;
        LastPrompt = prompt;
        LastReply = typeof(TReply);
        return _error is null ? Task.FromResult(_reply!) : Task.FromException<string>(_error);
    }
}
