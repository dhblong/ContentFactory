namespace ContentFactory.Ai;

/// <summary>Một lần gọi AI đang chờ trả lời.</summary>
public sealed record AiCall(string Name, long StartedAt);

/// <summary>Các lần gọi AI đang chạy trong cả app, để giao diện luôn cho thấy app đang chờ ai và đã bao lâu.</summary>
public sealed class AiActivity(TimeProvider clock)
{
    private readonly Lock _gate = new();
    private readonly List<AiCall> _calls = [];

    /// <summary>Có thể phát từ luồng bất kỳ.</summary>
    public event Action? Started;

    /// <summary>Lần gọi chờ lâu nhất và số lần gọi đang chạy; null khi AI rảnh.</summary>
    public (AiCall Oldest, int Count)? Current
    {
        get
        {
            lock (_gate)
            {
                return _calls.Count > 0 ? (_calls[0], _calls.Count) : null;
            }
        }
    }

    public async Task<T> TrackAsync<T>(string name, Func<Task<T>> call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);
        var running = new AiCall(name, clock.GetTimestamp());
        lock (_gate)
        {
            _calls.Add(running);
        }

        Started?.Invoke();
        try
        {
            // Có SDK không để ý lệnh hủy giữa chừng; WaitAsync bảo đảm bấm Hủy hoặc hết giờ là thoát ngay.
            return await call().WaitAsync(ct);
        }
        finally
        {
            lock (_gate)
            {
                _calls.RemoveAll(c => ReferenceEquals(c, running));
            }
        }
    }
}

internal sealed class TrackedJsonClient(IAiJsonClient inner, AiActivity activity) : IAiJsonClient
{
    public bool Supports(AiKind kind) => inner.Supports(kind);

    public Task<string> GenerateJsonAsync<TReply>(AiModelChoice model, string prompt, string schema, CancellationToken ct)
        where TReply : class, new() =>
        activity.TrackAsync(model.Name, () => inner.GenerateJsonAsync<TReply>(model, prompt, schema, ct), ct);
}

internal sealed class TrackedTextClient(IAiTextClient inner, AiActivity activity) : IAiTextClient
{
    public Task<AiTextReply> GenerateAsync(AiModelChoice model, AiTextRequest request, CancellationToken ct) =>
        activity.TrackAsync(model.Name, () => inner.GenerateAsync(model, request, ct), ct);
}
