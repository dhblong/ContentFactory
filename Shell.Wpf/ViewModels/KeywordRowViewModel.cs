using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Một dòng trong danh sách từ khóa; cập nhật tại chỗ khi tải lại để giữ dòng đang chọn.</summary>
public sealed partial class KeywordRowViewModel : ObservableObject
{
    internal static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    public KeywordRowViewModel(KeywordDto dto) => Update(dto);

    public long Id { get; private set; }

    [ObservableProperty]
    public partial string Text { get; private set; } = string.Empty;

    /// <summary>Lượng tìm kiếm trung bình tháng; null khi chưa có số liệu (sắp xếp xuống cuối).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VolumeText))]
    public partial long? Volume { get; private set; }

    public string VolumeText => Volume is { } v ? v.ToString("N0", Vietnamese) : "—";

    [ObservableProperty]
    public partial string CompetitionText { get; private set; } = "—";

    [ObservableProperty]
    public partial int LsiCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GroupCount))]
    public partial IReadOnlyList<int> GroupIds { get; private set; } = [];

    public int GroupCount => GroupIds.Count;

    [ObservableProperty]
    public partial string BidText { get; private set; } = "—";

    [ObservableProperty]
    public partial string SourceText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string UpdatedText { get; private set; } = "—";

    /// <summary>Vừa được thêm từ panel nhập; tô sáng để dễ thấy.</summary>
    [ObservableProperty]
    public partial bool IsHighlighted { get; set; }

    [ObservableProperty]
    public partial bool IsBulkSelected { get; set; }

    /// <summary>Kết quả lần lọc gần nhất ("Ký tự lạ", "AI: từ rác"…); rỗng khi chưa lọc hoặc từ được giữ.</summary>
    [ObservableProperty]
    public partial string FilterText { get; private set; } = string.Empty;

    /// <summary>Bị regex hoặc AI loại ở lần lọc gần nhất.</summary>
    [ObservableProperty]
    public partial bool IsRejected { get; private set; }

    public void ClearFilterResult() => (FilterText, IsRejected) = (string.Empty, false);

    public void MarkStrange() => (FilterText, IsRejected) = ("Ký tự lạ", true);

    public void ApplyVerdict(KeywordVerdict verdict) => (FilterText, IsRejected) = verdict switch
    {
        KeywordVerdict.Junk => ("AI: từ rác", true),
        KeywordVerdict.OffTopic => ("AI: lạc chủ đề", true),
        KeywordVerdict.Unchecked => ("AI chưa kiểm tra", false),
        _ => (string.Empty, false),
    };

    public void Update(KeywordDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        Id = dto.Id;
        Text = dto.Text;
        Volume = dto.Metrics.AvgMonthlySearches;
        CompetitionText = dto.Metrics.Competition switch
        {
            Competition.Low => "Thấp",
            Competition.Medium => "Trung bình",
            Competition.High => "Cao",
            _ => "—",
        };
        BidText = FormatBid(dto.Metrics.LowBidMicros, dto.Metrics.HighBidMicros);
        LsiCount = dto.LsiCount;
        GroupIds = dto.GroupIds;
        SourceText = dto.Source switch
        {
            KeywordSource.GoogleAds => "Google Ads",
            KeywordSource.SearchConsole => "Search Console",
            _ => "Nhập tay",
        };
        UpdatedText = dto.MetricsUpdatedAt is { } at ? at.ToLocalTime().ToString("dd/MM/yyyy", Vietnamese) : "—";
    }

    /// <summary>Giá thầu đầu trang thấp–cao; Google trả về micro-đơn vị theo tiền tệ của tài khoản Ads.</summary>
    private static string FormatBid(long? lowMicros, long? highMicros)
    {
        static string Units(long micros) => (micros / 1_000_000m).ToString("N0", Vietnamese);

        return (lowMicros, highMicros) switch
        {
            ({ } low, { } high) => $"{Units(low)} – {Units(high)}",
            ({ } low, null) => $"từ {Units(low)}",
            (null, { } high) => $"đến {Units(high)}",
            _ => "—",
        };
    }
}

/// <summary>Một mục trong bộ lọc nhóm; <see cref="Group"/> null là "Tất cả nhóm".</summary>
public sealed record GroupFilterItem(KeywordGroupDto? Group, string Title)
{
    public override string ToString() => Title;
}

/// <summary>Một nhóm trong khung "Quản lý nhóm", với tên đang sửa.</summary>
public sealed partial class GroupEditItem(KeywordGroupDto group) : ObservableObject
{
    public KeywordGroupDto Group { get; } = group;

    [ObservableProperty]
    public partial string Name { get; set; } = group.Name;
}
