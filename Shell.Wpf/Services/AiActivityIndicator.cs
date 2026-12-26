using CommunityToolkit.Mvvm.ComponentModel;
using ContentFactory.Ai;

namespace ContentFactory.Shell.Wpf.Services;

/// <summary>
/// Dòng "AI đang xử lý…" ở cuối cửa sổ. Chỉ hiện khi phải chờ từ một giây, và không chớp tắt giữa hai lô liền nhau.
/// Đổi thuộc tính từ luồng hẹn giờ được, vì WPF tự chuyển các thuộc tính đơn về luồng giao diện.
/// </summary>
public sealed partial class AiActivityIndicator : ObservableObject, IDisposable
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Slow = TimeSpan.FromSeconds(30);

    private readonly AiActivity _activity;
    private readonly TimeProvider _clock;
    private readonly ITimer _timer;

    public AiActivityIndicator(AiActivity activity, TimeProvider clock)
    {
        _activity = activity;
        _clock = clock;
        _timer = clock.CreateTimer(_ => Refresh(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        activity.Started += Start;
    }

    [ObservableProperty]
    public partial bool IsVisible { get; private set; }

    [ObservableProperty]
    public partial string Text { get; private set; } = string.Empty;

    public void Dispose()
    {
        _activity.Started -= Start;
        _timer.Dispose();
    }

    private void Start()
    {
        // Đang hiện thì đồng hồ đang chạy sẵn; đặt lại sẽ làm nhịp giây bị trễ mãi khi gọi dồn dập.
        if (!IsVisible)
        {
            _timer.Change(Tick, Tick);
        }
    }

    private void Refresh()
    {
        if (_activity.Current is not { } current)
        {
            IsVisible = false;
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            if (_activity.Current is not null)
            {
                // Có lần gọi mới chen vào đúng lúc đang tắt.
                _timer.Change(Tick, Tick);
            }

            return;
        }

        var waited = _clock.GetElapsedTime(current.Oldest.StartedAt);
        var many = current.Count > 1 ? $" {current.Count} yêu cầu" : "";
        Text = waited < Slow
            ? $"{current.Oldest.Name} đang xử lý{many}… {Duration(waited)}"
            : $"{current.Oldest.Name} trả lời chậm, app vẫn đang chờ{many}… {Duration(waited)}";
        IsVisible = true;
    }

    private static string Duration(TimeSpan time) =>
        time.TotalMinutes < 1 ? $"{(int)time.TotalSeconds} giây" : $"{(int)time.TotalMinutes} phút {time.Seconds:00} giây";
}
