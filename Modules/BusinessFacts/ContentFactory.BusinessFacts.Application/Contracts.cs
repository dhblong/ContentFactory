namespace ContentFactory.BusinessFacts.Application;

public enum FactKind
{
    Product,
    Policy,
    Experience,
    Question,
}

/// <summary>Thông tin chung, đưa vào mọi bài; ô trống được bỏ qua.</summary>
public sealed record BusinessInfo(string Brand, string Offer, string Area, string Strengths, string Contact, string Avoid)
{
    public static readonly BusinessInfo Empty = new("", "", "", "", "", "");
}

public sealed record BusinessProfileDto(Guid Id, string Name, BusinessInfo Info, int FactCount);

/// <param name="UsedFor">Các cụm từ cách nhau bằng dấu phẩy; trống là dùng cho mọi bài.</param>
/// <param name="ReviewBefore">Qua ngày này mà chưa kiểm tra lại thì mục không được gửi vào bài.</param>
public sealed record FactInput(FactKind Kind, string Name, string Content, string UsedFor, string? Link, DateOnly? ReviewBefore, bool Active = true);

public sealed record FactDto(Guid Id, FactInput Data)
{
    public bool IsExpired(DateOnly today) => Data.ReviewBefore < today;
}

/// <summary>Một mục AI tách từ tài liệu. <see cref="UnknownNumbers"/>: con số không có trong tài liệu, cần xem lại.</summary>
public sealed record ExtractedFact(FactKind Kind, string Name, string Content, string UsedFor, string Quote, IReadOnlyList<string> UnknownNumbers);

/// <param name="Dropped">Số mục bị loại vì câu gốc không có trong tài liệu.</param>
public sealed record ExtractionLot(int Number, int Total, IReadOnlyList<ExtractedFact> Facts, int Dropped, string? Error);
