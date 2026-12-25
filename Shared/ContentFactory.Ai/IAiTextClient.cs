using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace ContentFactory.Ai;

public sealed record AiTextRequest(string System, string User, int MaxOutputTokens);

public enum AiTextStop
{
    Complete,

    /// <summary>Hết giới hạn đầu ra khi bài chưa xong.</summary>
    Truncated,

    Refused,
}

/// <summary>Token null khi nhà cung cấp không báo. Token đầu ra gồm cả phần suy nghĩ vì phần đó cũng bị tính tiền.</summary>
public sealed record AiTextReply(string Text, AiTextStop Stop, long? InputTokens, long? OutputTokens);

public enum AiFailure
{
    /// <summary>Quá tải, mất mạng, hết thời gian chờ: thử lại được.</summary>
    Transient,

    RateLimited,

    /// <summary>Sai key, hết tiền, sai tên model: gọi tiếp cũng sẽ lỗi.</summary>
    Configuration,

    /// <summary>Riêng yêu cầu này không được chấp nhận.</summary>
    Rejected,
}

public sealed class AiCallException(AiFailure failure, string message, TimeSpan? retryAfter = null, Exception? inner = null) : AiException(message, inner)
{
    public AiFailure Failure { get; } = failure;

    public TimeSpan? RetryAfter { get; } = retryAfter;
}

/// <summary>Gọi AI một lần để lấy văn bản dài. Không tự thử lại: nơi gọi quyết định việc đó để đếm đúng số lần và chi phí.</summary>
public interface IAiTextClient
{
    /// <exception cref="AiCallException">Mọi lỗi khi gọi, thông báo tiếng Việt không chứa API key.</exception>
    Task<AiTextReply> GenerateAsync(AiModelChoice model, AiTextRequest request, CancellationToken ct);
}

/// <summary>Phần gọi riêng của từng nhà cung cấp.</summary>
internal interface IAiTextProvider
{
    bool Supports(AiKind kind);

    Task<AiTextReply> GenerateAsync(AiModelChoice model, AiTextRequest request, CancellationToken ct);
}

internal sealed class AiTextClient(IEnumerable<IAiTextProvider> providers) : IAiTextClient
{
    internal const string HttpClientName = "ContentFactory.Ai.Text";

    public async Task<AiTextReply> GenerateAsync(AiModelChoice model, AiTextRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(request);
        var provider = providers.FirstOrDefault(p => p.Supports(model.Kind))
            ?? throw new AiCallException(AiFailure.Configuration, $"Chưa hỗ trợ gọi {model.Name}.");
        try
        {
            return await provider.GenerateAsync(model, request, ct);
        }
        catch (AiCallException)
        {
            throw;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
        {
            throw new AiCallException(AiFailure.Transient, $"{model.Name} không trả lời kịp.", inner: ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new AiCallException(AiFailure.Transient, $"Không kết nối được tới {model.Name}: {AiJson.Redact(ex.Message, model.ApiKey)}", inner: ex);
        }
        catch (Exception ex)
        {
            throw new AiCallException(AiFailure.Rejected, $"{model.Name} lỗi: {AiJson.Redact(ex.Message, model.ApiKey)}", inner: ex);
        }
    }
}

internal static partial class AiHttpError
{
    // Nhà cung cấp dùng 400 hoặc 429 cho cả những lỗi mà thử lại cũng vô ích.
    private static readonly string[] AccountProblems = ["insufficient_quota", "credit balance is too low", "API key not valid", "API_KEY_INVALID"];

    public static AiCallException Create(AiModelChoice model, int status, string message, TimeSpan? retryAfter = null, Exception? inner = null, string? details = null)
    {
        var all = $"{message}\n{details}";
        var failure = AccountProblems.Any(p => all.Contains(p, StringComparison.OrdinalIgnoreCase)) ? AiFailure.Configuration : status switch
        {
            (int)HttpStatusCode.TooManyRequests => AiFailure.RateLimited,
            (int)HttpStatusCode.RequestTimeout or >= 500 => AiFailure.Transient,
            401 or 402 or 403 or 404 => AiFailure.Configuration,
            _ => AiFailure.Rejected,
        };
        return new AiCallException(
            failure, $"{model.Name} báo lỗi (HTTP {status}): {AiJson.Redact(message, model.ApiKey)}", retryAfter ?? DelayIn(all), inner);
    }

    // Gemini chỉ ghi thời gian chờ trong nội dung lỗi: "Please retry in 34.07s".
    private static TimeSpan? DelayIn(string message) =>
        RetryIn().Match(message) is { Success: true } match
        && double.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds) && seconds < 1_000_000
            ? TimeSpan.FromSeconds(seconds)
            : null;

    [GeneratedRegex(@"retry in (\d+(?:\.\d+)?)\s*s", RegexOptions.IgnoreCase)]
    private static partial Regex RetryIn();
}
