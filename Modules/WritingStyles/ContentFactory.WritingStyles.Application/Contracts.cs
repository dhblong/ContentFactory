namespace ContentFactory.WritingStyles.Application;

/// <summary>Bộ quy tắc văn phong; mục nào có nhiều ý thì mỗi ý một dòng.</summary>
public sealed record StyleGuide(
    string Address,
    string Tone,
    string Sentences,
    string Opening,
    string Closing,
    string Headings,
    string PreferredWords,
    string AvoidWords,
    string Examples)
{
    public static readonly StyleGuide Empty = new("", "", "", "", "", "", "", "", "");
}

/// <summary><see cref="Description"/> có thể trống: khi đó AI chỉ dựa vào tên và các mục đã điền.</summary>
public sealed record StyleBrief(string Name, string Description, StyleGuide Current);

public sealed record WritingStyleDto(Guid Id, string Name, StyleGuide Guide, int SampleCount);

/// <summary><see cref="Source"/>: link hoặc tên tệp gốc; null khi dán tay.</summary>
public sealed record SampleInput(string Title, string Content, string? Source);

public sealed record SampleDto(Guid Id, string Title, string Content, string? Source, bool Included, int WordCount);

/// <summary><see cref="ShortenedCount"/>: số bài chỉ gửi phần đầu và phần cuối vì quá dài.</summary>
public sealed record StyleAnalysis(StyleGuide Guide, int SampleCount, int ShortenedCount);

public sealed record ArticlePage(Uri Url, string Html);
