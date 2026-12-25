using CommunityToolkit.Mvvm.ComponentModel;
using ContentFactory.Keywords.Application.Contracts;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Một cụm LSI do AI đề xuất trong bản xem trước; cụm đã lưu thì bỏ tick và không chọn được.</summary>
public sealed partial class LsiCandidateViewModel(LsiCandidate candidate) : ObservableObject
{
    public LsiCandidate Candidate { get; } = candidate;

    public string Text => Candidate.Text;

    public string VolumeText => Candidate.AvgMonthlySearches is { } v ? v.ToString("N0", KeywordRowViewModel.Vietnamese) : "—";

    public bool IsEnabled => !Candidate.AlreadySaved;

    public string? Note => Candidate.AlreadySaved ? "đã có" : null;

    [ObservableProperty]
    public partial bool IsChecked { get; set; } = !candidate.AlreadySaved;
}
