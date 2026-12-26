using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ContentFactory.Ai;

/// <summary>Chọn client theo loại AI, gọi và đổi mọi lỗi thành thông báo tiếng Việt không lộ API key.</summary>
public static class AiJson
{
    // Giữ nguyên chữ có dấu trong prompt; dấu nháy và xuống dòng vẫn được thoát.
    public static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>SDK của Claude và Gemini có thể tự chờ rất lâu; quá mức này thì báo lỗi thay vì để người dùng đợi mãi.</summary>
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    public static async Task<string> CallAsync<TReply>(
        IEnumerable<IAiJsonClient> clients, AiModelChoice model, string prompt, string schema, CancellationToken ct, TimeSpan? timeout = null)
        where TReply : class, new()
    {
        ArgumentNullException.ThrowIfNull(model);
        var client = clients.FirstOrDefault(c => c.Supports(model.Kind))
            ?? throw new AiException($"Chưa hỗ trợ gọi {model.Name}.");

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout ?? DefaultTimeout);
        try
        {
            return ExtractObject(await client.GenerateJsonAsync<TReply>(model, prompt, schema, limit.Token));
        }
        catch (AiException)
        {
            throw;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            // Không do người dùng hủy: hết thời gian chờ.
            throw new AiException($"{model.Name} không trả lời kịp. Hãy thử lại hoặc chọn AI khác.", ex);
        }
        catch (Exception ex)
        {
            throw new AiException($"{model.Name} lỗi: {Redact(ex.Message, model.ApiKey)}", ex);
        }
    }

    /// <summary>Đưa chữ của người dùng vào prompt dưới dạng chuỗi JSON, để không lẫn với lời dặn.</summary>
    public static string Quote(string text) => JsonSerializer.Serialize(text, Readable);

    /// <summary>Các AI không nhận schema, phải tả dạng JSON ngay trong prompt.</summary>
    public static bool NeedsJsonHint(AiKind kind) => kind is AiKind.OpenAI or AiKind.DeepSeek or AiKind.OpenAICompatible;

    /// <summary>Các số nguyên trong mảng; model không theo schema đôi khi trả số trong ngoặc kép.</summary>
    public static HashSet<int> Numbers(JsonElement array)
    {
        var numbers = new HashSet<int>();
        foreach (var item in array.EnumerateArray())
        {
            if (Number(item) is { } number)
            {
                numbers.Add(number);
            }
        }

        return numbers;
    }

    public static int? Number(JsonElement item) => item.ValueKind switch
    {
        JsonValueKind.Number when item.TryGetInt32(out var number) => number,
        JsonValueKind.String when int.TryParse(item.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) => number,
        _ => null,
    };

    public static string Redact(string message, string apiKey) =>
        string.IsNullOrEmpty(apiKey) ? message : message.Replace(apiKey, "***", StringComparison.Ordinal);

    /// <summary>
    /// Lấy đối tượng JSON trong câu trả lời: một số model vẫn viết phần suy nghĩ, lời dẫn hoặc bọc ```json dù đã yêu cầu JSON thuần.
    /// Có nhiều đối tượng thì lấy cái dài nhất; không có thì trả nguyên văn để nơi gọi báo lỗi.
    /// </summary>
    public static string ExtractObject(string reply)
    {
        const string ThinkStart = "<think>";
        const string ThinkEnd = "</think>";
        var text = reply.Trim();
        if (text.LastIndexOf(ThinkEnd, StringComparison.Ordinal) is var end and >= 0)
        {
            text = text[(end + ThinkEnd.Length)..].Trim();
        }
        else if (text.StartsWith(ThinkStart, StringComparison.Ordinal))
        {
            // Bị cắt khi còn đang suy nghĩ: JSON trong đó chỉ là nháp.
            return "";
        }

        var bytes = Encoding.UTF8.GetBytes(text);
        var best = (Start: 0, Length: 0);
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'{' && ObjectLength(bytes.AsSpan(i)) is var length and > 0)
            {
                best = length > best.Length ? (i, length) : best;
                i += length - 1;
            }
        }

        return best.Length > 0 ? Encoding.UTF8.GetString(bytes, best.Start, best.Length) : text;
    }

    /// <summary>Độ dài đối tượng JSON hoàn chỉnh ở đầu đoạn; 0 nếu không phải JSON hợp lệ.</summary>
    private static int ObjectLength(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var reader = new Utf8JsonReader(bytes);
            reader.Read();
            reader.Skip();
            return (int)reader.BytesConsumed;
        }
        catch (JsonException)
        {
            return 0;
        }
    }
}
