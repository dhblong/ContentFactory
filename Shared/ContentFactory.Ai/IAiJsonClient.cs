namespace ContentFactory.Ai;

/// <summary>Gửi prompt tới một loại AI và trả JSON thô.</summary>
public interface IAiJsonClient
{
    bool Supports(AiKind kind);

    /// <typeparam name="TReply">Lớp trả lời, khóa JSON là tên thuộc tính viết kiểu camelCase; phải khớp với <paramref name="schema"/>.</typeparam>
    Task<string> GenerateJsonAsync<TReply>(AiModelChoice model, string prompt, string schema, CancellationToken ct)
        where TReply : class, new();
}
