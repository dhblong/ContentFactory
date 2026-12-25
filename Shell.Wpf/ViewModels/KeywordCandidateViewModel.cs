using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Một dòng trong bản xem trước của panel "Thêm từ khóa".</summary>
public sealed partial class KeywordCandidateViewModel(KeywordCandidate candidate) : ObservableObject
{
    private static CultureInfo Vietnamese => KeywordRowViewModel.Vietnamese;

    public KeywordCandidate Candidate { get; } = candidate;

    public string Text => Candidate.Text;

    public long? Volume => Candidate.Metrics.AvgMonthlySearches;

    public string VolumeText => Volume is { } v ? v.ToString("N0", Vietnamese) : "—";

    public string CompetitionText => Candidate.Metrics.Competition switch
    {
        Competition.Low => "Thấp",
        Competition.Medium => "Trung bình",
        Competition.High => "Cao",
        _ => "—",
    };

    public string StatusText => Verdict switch
    {
        KeywordVerdict.Junk => "AI: từ rác",
        KeywordVerdict.OffTopic => "AI: lạc chủ đề",
        KeywordVerdict.Unchecked => "AI chưa kiểm tra",
        KeywordVerdict.Keep when Candidate.Status == CandidateStatus.Strange => "AI: giữ lại",
        _ => CandidateStatusText,
    };

    private string CandidateStatusText => Candidate.Status switch
    {
        CandidateStatus.Existing => "Đã có trong kho",
        CandidateStatus.Merged => $"Đã gộp vào \"{Candidate.MergedInto}\"",
        CandidateStatus.Invalid => "Không hợp lệ",
        CandidateStatus.Strange => "Ký tự lạ",
        _ => "Mới",
    };

    public bool IsEnabled => Candidate.Selectable;

    /// <summary>Kết quả lọc bằng AI; null khi chưa gửi AI.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsFilteredOut))]
    public partial KeywordVerdict? Verdict { get; private set; }

    /// <summary>Bị regex hoặc AI loại: chỉ tick lại được từng dòng, không theo "chọn tất cả" hay ngưỡng.</summary>
    public bool IsFilteredOut =>
        Verdict is KeywordVerdict.Junk or KeywordVerdict.OffTopic
        || (Candidate.Status == CandidateStatus.Strange && Verdict != KeywordVerdict.Keep);

    public void ApplyVerdict(KeywordVerdict verdict)
    {
        Verdict = verdict;
        if (verdict is KeywordVerdict.Junk or KeywordVerdict.OffTopic)
        {
            IsChecked = false;
        }
    }

    public string ImpressionsText => Candidate.Search?.Impressions.ToString("N0", Vietnamese) ?? "—";

    public string ClicksText => Candidate.Search?.Clicks.ToString("N0", Vietnamese) ?? "—";

    public string PositionText => Candidate.Search?.Position.ToString("0.0", Vietnamese) ?? "—";

    /// <summary>Chỉ dòng chọn được mới giữ được dấu tick.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; } = candidate.Status == CandidateStatus.New;

    partial void OnIsCheckedChanged(bool value)
    {
        if (value && !IsEnabled)
        {
            IsChecked = false;
        }
    }
}
