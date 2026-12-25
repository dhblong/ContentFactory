using ContentFactory.Ai;
using ContentFactory.Keywords.Application;

namespace ContentFactory.Keywords.Infrastructure.Lsi;

internal static class KeywordAi
{
    /// <summary>Gọi AI; lỗi được đổi sang loại lỗi mà module Từ khóa xử lý.</summary>
    public static async Task<string> CallAsync<TReply>(
        IEnumerable<IAiJsonClient> clients, AiModelChoice model, string prompt, string schema, CancellationToken ct)
        where TReply : class, new()
    {
        try
        {
            return await AiJson.CallAsync<TReply>(clients, model, prompt, schema, ct);
        }
        catch (AiException ex)
        {
            throw new KeywordSourceException(ex.Message, ex);
        }
    }
}
